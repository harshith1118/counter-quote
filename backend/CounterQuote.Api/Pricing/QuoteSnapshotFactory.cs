using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Pricing;

public sealed record RateCardValues(string RateCardId, string RateCardVersion);

public sealed record QuoteMetadata(
    string Status,
    string? Fingerprint,
    string? RateCardId,
    string? RateCardVersion,
    IReadOnlyList<string> Reasons);

public sealed record QuoteComputationResult(string Json, decimal? TotalPrice, string? CurrencyCode);

/// <summary>
/// Generates quote snapshots. Demo estimates are calculated from backend-owned rate cards.
/// Legacy Phase 2 incomplete/draft quotes remain readable.
/// </summary>
public sealed class QuoteSnapshotFactory(QuoteFingerprintService fingerprint)
{
    private const int SquareInchesPerSquareFoot = 144;
    private const int InchesPerFoot = 12;
    private const string FingerprintPrefix = "sha256:";

    private static readonly string[] RootProperties =
    [
        "schemaVersion",
        "status",
        "estimateClass",
        "generatedAtUtc",
        "fingerprint",
        "geometry",
        "requestedRateCard",
        "reasons",
        "pricing"
    ];

    private static readonly string[] GeometryProperties = ["area", "perimeter", "edges", "corners"];
    private static readonly string[] AreaProperties = ["sqIn", "sqFt"];
    private static readonly string[] PerimeterProperties = ["in", "runningFt"];
    private static readonly string[] EdgeProperties = ["id", "lengthIn", "lengthRunningFt"];
    private static readonly string[] CornerProperties = ["id", "classification"];

    private static readonly string[] LegacyRequestedRateCardProperties =
    [
        "rateCardId",
        "rateCardVersion",
        "resolutionState",
        "resolutionAttempted"
    ];

    private static readonly string[] ResolvedRequestedRateCardProperties =
    [
        "rateCardId",
        "rateCardVersion",
        "resolutionState",
        "resolutionAttempted",
        "isDemo",
        "status",
        "market",
        "pricingBasis",
        "gstConfigured",
        "contentHash"
    ];

    private static readonly string[] LegacyPricingProperties = ["currencyCode", "subtotal", "total"];
    private static readonly string[] DetailedPricingProperties =
    [
        "currencyCode",
        "subtotal",
        "total",
        "gstConfigured",
        "isDemo",
        "charges",
        "lineItems"
    ];

    private static readonly string[] ChargeProperties = ["amount", "currencyCode"];

    private static readonly string[] AllowedReasons =
    [
        "pricingRatesUnconfigured",
        "gstUnconfigured",
        "cornerRateUnavailable",
        "sinkCutoutRateUnavailable",
        "rateCardResolutionUnavailableInPhase2",
        "unclassifiedEdges",
        "unclassifiedCorners",
        "rateCardNotFound",
        "pricingRateMissing"
    ];

    private static readonly string[] AllowedCornerClassifications =
        Enum.GetValues<CornerClassification>().Select(CanonicalJson.EnumName).ToArray();

    public string CreateDraft(DateTime generatedAtUtc, RateCard? requestedRateCard = null)
    {
        using var buffer = new MemoryStream();
        using (var writer = CreateWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("status", "draft");
            writer.WriteString("estimateClass", "notApplicable");
            writer.WriteString("generatedAtUtc", FormatTimestamp(generatedAtUtc));
            writer.WriteNull("fingerprint");
            writer.WriteNull("geometry");
            if (requestedRateCard is null)
                writer.WriteNull("requestedRateCard");
            else
                WriteResolvedRequestedRateCard(writer, requestedRateCard);
            writer.WritePropertyName("reasons");
            writer.WriteStartArray();
            writer.WriteEndArray();
            WriteLegacyPricing(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public QuoteComputationResult CreateForDesign(
        string canonicalDesignJson,
        ValidatedDesign design,
        JobGeometry geometry,
        string material,
        RateCard rateCard,
        DateTime generatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(rateCard);

        string computedFingerprint = fingerprint.Compute(
            canonicalDesignJson,
            material,
            rateCard.RateCardId,
            rateCard.RateCardVersion);

        var reasons = new List<string>();
        bool hasUnclassifiedEdges = design.Edges.Any(e => e.Role == EdgeRole.Unclassified);
        bool hasUnclassifiedCorners = design.Corners.Any(c => c.Role == CornerRole.Unclassified);
        if (hasUnclassifiedEdges) reasons.Add("unclassifiedEdges");
        if (hasUnclassifiedCorners) reasons.Add("unclassifiedCorners");
        if (!rateCard.GstConfigured) reasons.Add("gstUnconfigured");

        bool canPrice = reasons.Count == (rateCard.GstConfigured ? 0 : 1) && !hasUnclassifiedEdges && !hasUnclassifiedCorners;
        // GST being unconfigured is informational for demo, but pricing can still be calculated if rates exist.
        // Unclassified prevents completion.
        bool isComplete = !hasUnclassifiedEdges && !hasUnclassifiedCorners && CanCalculateAll(design, material, rateCard, reasons);

        if (isComplete)
        {
            // keep only informational gstUnconfigured reason? No - complete estimate should have no blocking reasons.
            reasons.RemoveAll(r => r == "gstUnconfigured");
            return CreateComplete(canonicalDesignJson, design, geometry, material, rateCard, generatedAtUtc, computedFingerprint);
        }

        // Ensure gstUnconfigured is present as informational/blocking context as needed? For incomplete, include it.
        if (!rateCard.GstConfigured && !reasons.Contains("gstUnconfigured"))
            reasons.Add("gstUnconfigured");
        reasons = OrderReasons(reasons);

        using var buffer = new MemoryStream();
        using (var writer = CreateWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("status", "incomplete");
            writer.WriteString("estimateClass", rateCard.IsDemo ? "demoEstimateUnavailable" : "unavailable");
            writer.WriteString("generatedAtUtc", FormatTimestamp(generatedAtUtc));
            writer.WriteString("fingerprint", computedFingerprint);
            WriteGeometry(writer, geometry);
            WriteResolvedRequestedRateCard(writer, rateCard);
            WriteReasons(writer, reasons);
            WriteLegacyPricing(writer);
            writer.WriteEndObject();
        }

        return new QuoteComputationResult(Encoding.UTF8.GetString(buffer.ToArray()), null, null);
    }

    private QuoteComputationResult CreateComplete(
        string canonicalDesignJson,
        ValidatedDesign design,
        JobGeometry geometry,
        string material,
        RateCard rateCard,
        DateTime generatedAtUtc,
        string computedFingerprint)
    {
        decimal areaSqFt = geometry.AreaSqFt;
        decimal materialRate = rateCard.MaterialRatesPerSqFt[material];
        decimal materialCharge = RoundMoney(areaSqFt * materialRate);
        decimal fabricationCharge = RoundMoney(areaSqFt * rateCard.FabricationInstallationPerSqFt);

        decimal edgeCharge = 0m;
        var edgeLineItems = new List<(string Id, string Profile, decimal LengthFt, decimal Rate, decimal Amount)>();
        foreach (CanonicalEdgeSelection edge in design.Edges.Where(e => e.Role == EdgeRole.Finish))
        {
            string profile = CanonicalJson.EnumName(edge.ProfileId!.Value);
            decimal lengthFt = geometry.Edges.Single(e => e.Id == edge.Id).LengthRunningFt;
            decimal rate = rateCard.EdgeProfileRatesPerRunningFt[profile];
            decimal amount = RoundMoney(lengthFt * rate);
            edgeCharge += amount;
            edgeLineItems.Add((edge.Id, profile, lengthFt, rate, amount));
        }

        decimal cornerCharge = 0m;
        var cornerLineItems = new List<(string Id, string Treatment, decimal Rate, decimal Amount)>();
        foreach (CanonicalCornerSelection corner in design.Corners.Where(c => c.Role == CornerRole.Finish))
        {
            string treatment = CanonicalJson.EnumName(corner.TreatmentId!.Value);
            decimal rate = rateCard.CornerTreatmentRatesEach[treatment];
            decimal amount = RoundMoney(rate);
            cornerCharge += amount;
            cornerLineItems.Add((corner.Id, treatment, rate, amount));
        }

        decimal sinkCharge = RoundMoney(design.SinkCutoutCount * rateCard.SinkCutoutRateEach);
        decimal subtotal = materialCharge + fabricationCharge + edgeCharge + cornerCharge + sinkCharge;
        decimal total = subtotal; // GST excluded/not configured

        using var buffer = new MemoryStream();
        using (var writer = CreateWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("status", "complete");
            writer.WriteString("estimateClass", rateCard.IsDemo ? "demoEstimate" : "estimate");
            writer.WriteString("generatedAtUtc", FormatTimestamp(generatedAtUtc));
            writer.WriteString("fingerprint", computedFingerprint);
            WriteGeometry(writer, geometry);
            WriteResolvedRequestedRateCard(writer, rateCard);
            writer.WritePropertyName("reasons");
            writer.WriteStartArray();
            writer.WriteEndArray();

            writer.WritePropertyName("pricing");
            writer.WriteStartObject();
            writer.WriteString("currencyCode", rateCard.CurrencyCode);
            CanonicalJson.WriteDecimal(writer, "subtotal", subtotal);
            CanonicalJson.WriteDecimal(writer, "total", total);
            writer.WriteBoolean("gstConfigured", rateCard.GstConfigured);
            writer.WriteBoolean("isDemo", rateCard.IsDemo);

            writer.WritePropertyName("charges");
            writer.WriteStartObject();
            WriteCharge(writer, "material", materialCharge, rateCard.CurrencyCode);
            WriteCharge(writer, "fabricationInstallation", fabricationCharge, rateCard.CurrencyCode);
            WriteCharge(writer, "edgeProfiling", edgeCharge, rateCard.CurrencyCode);
            WriteCharge(writer, "cornerTreatment", cornerCharge, rateCard.CurrencyCode);
            WriteCharge(writer, "sinkCutouts", sinkCharge, rateCard.CurrencyCode);
            writer.WriteEndObject();

            writer.WritePropertyName("lineItems");
            writer.WriteStartObject();

            writer.WritePropertyName("material");
            writer.WriteStartObject();
            writer.WriteString("material", material);
            CanonicalJson.WriteDecimal(writer, "areaSqFt", areaSqFt);
            CanonicalJson.WriteDecimal(writer, "ratePerSqFt", materialRate);
            CanonicalJson.WriteDecimal(writer, "amount", materialCharge);
            writer.WriteEndObject();

            writer.WritePropertyName("fabricationInstallation");
            writer.WriteStartObject();
            CanonicalJson.WriteDecimal(writer, "areaSqFt", areaSqFt);
            CanonicalJson.WriteDecimal(writer, "ratePerSqFt", rateCard.FabricationInstallationPerSqFt);
            CanonicalJson.WriteDecimal(writer, "amount", fabricationCharge);
            writer.WriteEndObject();

            writer.WritePropertyName("edgeProfiling");
            writer.WriteStartArray();
            foreach (var item in edgeLineItems)
            {
                writer.WriteStartObject();
                writer.WriteString("edgeId", item.Id);
                writer.WriteString("profileId", item.Profile);
                CanonicalJson.WriteDecimal(writer, "lengthRunningFt", item.LengthFt);
                CanonicalJson.WriteDecimal(writer, "ratePerRunningFt", item.Rate);
                CanonicalJson.WriteDecimal(writer, "amount", item.Amount);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WritePropertyName("cornerTreatment");
            writer.WriteStartArray();
            foreach (var item in cornerLineItems)
            {
                writer.WriteStartObject();
                writer.WriteString("cornerId", item.Id);
                writer.WriteString("treatmentId", item.Treatment);
                CanonicalJson.WriteDecimal(writer, "rateEach", item.Rate);
                CanonicalJson.WriteDecimal(writer, "amount", item.Amount);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WritePropertyName("sinkCutouts");
            writer.WriteStartObject();
            writer.WriteNumber("count", design.SinkCutoutCount);
            CanonicalJson.WriteDecimal(writer, "rateEach", rateCard.SinkCutoutRateEach);
            CanonicalJson.WriteDecimal(writer, "amount", sinkCharge);
            writer.WriteEndObject();

            writer.WriteEndObject(); // lineItems
            writer.WriteEndObject(); // pricing
            writer.WriteEndObject();
        }

        return new QuoteComputationResult(Encoding.UTF8.GetString(buffer.ToArray()), total, rateCard.CurrencyCode);
    }

    private static bool CanCalculateAll(ValidatedDesign design, string material, RateCard rateCard, List<string> reasons)
    {
        bool ok = true;
        if (!rateCard.MaterialRatesPerSqFt.ContainsKey(material))
        {
            reasons.Add("pricingRateMissing");
            ok = false;
        }

        foreach (CanonicalEdgeSelection edge in design.Edges.Where(e => e.Role == EdgeRole.Finish))
        {
            string profile = CanonicalJson.EnumName(edge.ProfileId!.Value);
            if (!rateCard.EdgeProfileRatesPerRunningFt.ContainsKey(profile))
            {
                reasons.Add("pricingRateMissing");
                ok = false;
            }
        }

        foreach (CanonicalCornerSelection corner in design.Corners.Where(c => c.Role == CornerRole.Finish))
        {
            string treatment = CanonicalJson.EnumName(corner.TreatmentId!.Value);
            if (!rateCard.CornerTreatmentRatesEach.ContainsKey(treatment))
            {
                reasons.Add("pricingRateMissing");
                ok = false;
            }
        }

        return ok;
    }

    private static decimal RoundMoney(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static void WriteCharge(Utf8JsonWriter writer, string name, decimal amount, string currencyCode)
    {
        writer.WritePropertyName(name);
        writer.WriteStartObject();
        CanonicalJson.WriteDecimal(writer, "amount", amount);
        writer.WriteString("currencyCode", currencyCode);
        writer.WriteEndObject();
    }

    public bool TryReadMetadata(string json, out QuoteMetadata metadata, out string? error)
    {
        metadata = null!;
        error = null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                throw new JsonException("Quote JSON root must be an object.");

            StrictJsonValidation.RejectDuplicateProperties(root);
            RequireExactProperties(root, RootProperties, "quote root");
            RequireSchemaVersion(root);

            string status = RequireString(root, "status");
            if (status is not ("draft" or "incomplete" or "complete"))
                throw new JsonException($"Unsupported quote status '{status}'.");

            string estimateClass = RequireString(root, "estimateClass");
            ValidateEstimateClass(status, estimateClass);
            RequireRoundTripTimestamp(root);

            string? storedFingerprint = ReadNullableString(root, "fingerprint");
            ValidateFingerprint(status, storedFingerprint);

            ValidateGeometry(RequireProperty(root, "geometry"), status);
            (string? rateCardId, string? rateCardVersion) = ReadRequestedRateCard(root);
            IReadOnlyList<string> reasons = ReadReasons(root, status, estimateClass, rateCardId is not null);
            ValidatePricing(RequireProperty(root, "pricing"), status);

            metadata = new QuoteMetadata(status, storedFingerprint, rateCardId, rateCardVersion, reasons);
            return true;
        }
        catch (JsonException exception)
        {
            error = $"Stored quote JSON is invalid: {exception.Message}";
            return false;
        }
        catch (OverflowException exception)
        {
            error = $"Stored quote JSON is invalid: {exception.Message}";
            return false;
        }
    }

    private static void ValidateEstimateClass(string status, string estimateClass)
    {
        bool ok = status switch
        {
            "draft" => estimateClass == "notApplicable",
            "incomplete" => estimateClass is "unavailable" or "demoEstimateUnavailable",
            "complete" => estimateClass is "demoEstimate" or "estimate",
            _ => false
        };
        if (!ok)
            throw new JsonException($"Quote estimateClass '{estimateClass}' does not match status '{status}'.");
    }

    private static void ValidateFingerprint(string status, string? storedFingerprint)
    {
        if (status == "draft")
        {
            if (storedFingerprint is not null)
                throw new JsonException("Draft quote must not have a fingerprint.");
            return;
        }

        if (!IsValidFingerprint(storedFingerprint))
            throw new JsonException($"{(status == "complete" ? "Complete" : "Incomplete")} quote requires a valid sha256 fingerprint.");
    }

    private static void ValidatePricing(JsonElement pricing, string status)
    {
        if (pricing.ValueKind != JsonValueKind.Object)
            throw new JsonException("Quote pricing must be an object.");

        if (status == "complete")
        {
            RequireExactProperties(pricing, DetailedPricingProperties, "pricing");
            RequireString(pricing, "currencyCode");
            RequireNumber(pricing, "subtotal", "pricing");
            RequireNumber(pricing, "total", "pricing");
            _ = RequireBoolean(pricing, "gstConfigured", "pricing");
            _ = RequireBoolean(pricing, "isDemo", "pricing");
            JsonElement charges = RequireProperty(pricing, "charges");
            if (charges.ValueKind != JsonValueKind.Object)
                throw new JsonException("Quote pricing.charges must be an object.");
            JsonElement lineItems = RequireProperty(pricing, "lineItems");
            if (lineItems.ValueKind != JsonValueKind.Object)
                throw new JsonException("Quote pricing.lineItems must be an object.");
            return;
        }

        // draft/incomplete: accept legacy null-pricing or detailed pricing (forward tolerant read not needed now)
        if (HasExactProperties(pricing, LegacyPricingProperties))
        {
            RequireNull(pricing, "currencyCode");
            RequireNull(pricing, "subtotal");
            RequireNull(pricing, "total");
            return;
        }

        if (HasExactProperties(pricing, DetailedPricingProperties))
        {
            // Allow detailed pricing object on incomplete if present for forward compat; validate types.
            ReadNullableString(pricing, "currencyCode");
            return;
        }

        throw new JsonException("Quote pricing has an unsupported shape.");
    }

    private static bool HasExactProperties(JsonElement obj, string[] expected)
    {
        var names = obj.EnumerateObject().Select(p => p.Name).ToArray();
        return names.Length == expected.Length && expected.All(e => names.Contains(e, StringComparer.Ordinal));
    }

    private static void RequireExactProperties(JsonElement parent, string[] expected, string label)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in parent.EnumerateObject())
        {
            string name = property.Name;
            if (!seen.Add(name))
                throw new JsonException($"Duplicate quote property '{name}' in {label}.");
            if (!expected.Contains(name))
                throw new JsonException($"Unexpected quote property '{name}' in {label}.");
        }

        foreach (string name in expected)
        {
            if (!seen.Contains(name))
                throw new JsonException($"Quote {label} is missing '{name}'.");
        }
    }

    private static void RequireRoundTripTimestamp(JsonElement root)
    {
        string value = RequireString(root, "generatedAtUtc");
        if (!DateTime.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
            throw new JsonException("Quote generatedAtUtc must be a round-trip ISO 8601 timestamp.");
    }

    private static bool IsValidFingerprint(string? value)
    {
        if (value is null || !value.StartsWith(FingerprintPrefix, StringComparison.Ordinal))
            return false;
        string hex = value[FingerprintPrefix.Length..];
        if (hex.Length != 64) return false;
        foreach (char character in hex)
            if (!Uri.IsHexDigit(character)) return false;
        return true;
    }

    private static void ValidateGeometry(JsonElement geometry, string status)
    {
        if (status == "draft")
        {
            if (geometry.ValueKind != JsonValueKind.Null)
                throw new JsonException("Draft quote geometry must be null.");
            return;
        }

        if (geometry.ValueKind != JsonValueKind.Object)
            throw new JsonException("Quote requires a geometry object.");

        RequireExactProperties(geometry, GeometryProperties, "geometry");
        JsonElement area = RequireProperty(geometry, "area");
        RequireExactProperties(area, AreaProperties, "geometry.area");
        decimal areaSqIn = RequireNumber(area, "sqIn", "geometry.area");
        decimal areaSqFt = RequireNumber(area, "sqFt", "geometry.area");
        RequireDecimalRelationship(areaSqFt, areaSqIn / SquareInchesPerSquareFoot, "geometry.area.sqFt");

        JsonElement perimeter = RequireProperty(geometry, "perimeter");
        RequireExactProperties(perimeter, PerimeterProperties, "geometry.perimeter");
        decimal perimeterIn = RequireNumber(perimeter, "in", "geometry.perimeter");
        decimal perimeterRunningFt = RequireNumber(perimeter, "runningFt", "geometry.perimeter");
        RequireDecimalRelationship(perimeterRunningFt, perimeterIn / InchesPerFoot, "geometry.perimeter.runningFt");

        JsonElement edges = RequireArray(geometry, "edges", "geometry");
        JsonElement corners = RequireArray(geometry, "corners", "geometry");
        int count = edges.GetArrayLength();
        if (count is not (4 or 6 or 8))
            throw new JsonException("Quote geometry must contain 4, 6, or 8 edges.");
        if (corners.GetArrayLength() != count)
            throw new JsonException("Quote geometry edge and corner counts must match.");

        decimal summedEdgeLengths = 0m;
        int index = 0;
        foreach (JsonElement edge in edges.EnumerateArray())
        {
            if (edge.ValueKind != JsonValueKind.Object)
                throw new JsonException($"Quote geometry edge '{index}' must be an object.");
            string label = $"geometry.edges[{index}]";
            RequireExactProperties(edge, EdgeProperties, label);
            string id = RequireString(edge, "id");
            if (!string.Equals(id, $"edge-{index}", StringComparison.Ordinal))
                throw new JsonException($"Quote geometry edge '{id}' is not in canonical order.");
            decimal lengthIn = RequireNumber(edge, "lengthIn", label);
            decimal lengthRunningFt = RequireNumber(edge, "lengthRunningFt", label);
            RequireDecimalRelationship(lengthRunningFt, lengthIn / InchesPerFoot, $"{label}.lengthRunningFt");
            summedEdgeLengths += lengthIn;
            index++;
        }
        RequireDecimalRelationship(perimeterIn, summedEdgeLengths, "geometry.perimeter.in");

        index = 0;
        foreach (JsonElement corner in corners.EnumerateArray())
        {
            if (corner.ValueKind != JsonValueKind.Object)
                throw new JsonException($"Quote geometry corner '{index}' must be an object.");
            string label = $"geometry.corners[{index}]";
            RequireExactProperties(corner, CornerProperties, label);
            string id = RequireString(corner, "id");
            if (!string.Equals(id, $"corner-{index}", StringComparison.Ordinal))
                throw new JsonException($"Quote geometry corner '{id}' is not in canonical order.");
            string classification = RequireString(corner, "classification");
            if (!AllowedCornerClassifications.Contains(classification))
                throw new JsonException($"Unsupported quote corner classification '{classification}'.");
            index++;
        }
    }

    private static IReadOnlyList<string> ReadReasons(JsonElement root, string status, string estimateClass, bool hasRateCard)
    {
        JsonElement element = RequireProperty(root, "reasons");
        if (element.ValueKind != JsonValueKind.Array)
            throw new JsonException("Quote reasons must be an array.");

        var values = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int previousOrder = -1;
        foreach (JsonElement reason in element.EnumerateArray())
        {
            if (reason.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(reason.GetString()))
                throw new JsonException("Quote reasons must contain non-empty strings.");
            string code = reason.GetString()!;
            if (!AllowedReasons.Contains(code))
                throw new JsonException($"Unsupported quote reason '{code}'.");
            if (!seen.Add(code))
                throw new JsonException($"Duplicate quote reason '{code}'.");
            int order = Array.IndexOf(AllowedReasons, code);
            if (order <= previousOrder)
                throw new JsonException("Quote reasons are not in canonical order.");
            previousOrder = order;
            values.Add(code);
        }

        if (status == "draft" && values.Count > 0)
            throw new JsonException("Draft quote reasons must be empty.");
        if (status == "complete" && values.Count > 0)
            throw new JsonException("Complete quote reasons must be empty.");

        if (status == "incomplete")
        {
            // Legacy Phase 2 quotes had base reasons pricingRatesUnconfigured+gstUnconfigured and optional others.
            // New demo quotes may have unclassified/pricingRateMissing/gstUnconfigured etc. Be tolerant but require at least one reason.
            if (values.Count == 0)
                throw new JsonException("Incomplete quote requires at least one reason.");
        }

        return values;
    }

    private static JsonElement RequireArray(JsonElement parent, string name, string label)
    {
        JsonElement value = RequireProperty(parent, name);
        if (value.ValueKind != JsonValueKind.Array)
            throw new JsonException($"Quote field '{label}.{name}' must be an array.");
        return value;
    }

    private static decimal RequireNumber(JsonElement parent, string name, string label)
    {
        JsonElement value = RequireProperty(parent, name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out decimal result))
            throw new JsonException($"Quote field '{label}.{name}' must be a number.");
        return result;
    }

    private static bool RequireBoolean(JsonElement parent, string name, string label)
    {
        JsonElement value = RequireProperty(parent, name);
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new JsonException($"Quote field '{label}.{name}' must be a boolean.");
        return value.GetBoolean();
    }

    private static void RequireDecimalRelationship(decimal value, decimal expected, string field)
    {
        if (value != expected)
            throw new JsonException($"Quote field '{field}' is inconsistent.");
    }

    private static Utf8JsonWriter CreateWriter(Stream buffer) => new(
        buffer,
        new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = false
        });

    private static string FormatTimestamp(DateTime value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static void WriteGeometry(Utf8JsonWriter writer, JobGeometry geometry)
    {
        writer.WritePropertyName("geometry");
        writer.WriteStartObject();
        writer.WritePropertyName("area");
        writer.WriteStartObject();
        CanonicalJson.WriteDecimal(writer, "sqIn", geometry.AreaSqIn);
        CanonicalJson.WriteDecimal(writer, "sqFt", geometry.AreaSqFt);
        writer.WriteEndObject();
        writer.WritePropertyName("perimeter");
        writer.WriteStartObject();
        CanonicalJson.WriteDecimal(writer, "in", geometry.PerimeterIn);
        CanonicalJson.WriteDecimal(writer, "runningFt", geometry.PerimeterRunningFt);
        writer.WriteEndObject();
        writer.WritePropertyName("edges");
        writer.WriteStartArray();
        foreach (EdgeGeometry edge in geometry.Edges)
        {
            writer.WriteStartObject();
            writer.WriteString("id", edge.Id);
            CanonicalJson.WriteDecimal(writer, "lengthIn", edge.LengthIn);
            CanonicalJson.WriteDecimal(writer, "lengthRunningFt", edge.LengthRunningFt);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WritePropertyName("corners");
        writer.WriteStartArray();
        foreach (CornerGeometry corner in geometry.Corners)
        {
            writer.WriteStartObject();
            writer.WriteString("id", corner.Id);
            writer.WriteString("classification", CanonicalJson.EnumName(corner.Classification));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteResolvedRequestedRateCard(Utf8JsonWriter writer, RateCard rateCard)
    {
        writer.WritePropertyName("requestedRateCard");
        writer.WriteStartObject();
        writer.WriteString("rateCardId", rateCard.RateCardId);
        writer.WriteString("rateCardVersion", rateCard.RateCardVersion);
        writer.WriteString("resolutionState", "resolved");
        writer.WriteBoolean("resolutionAttempted", true);
        writer.WriteBoolean("isDemo", rateCard.IsDemo);
        writer.WriteString("status", rateCard.Status.ToString());
        writer.WriteString("market", rateCard.Market);
        writer.WriteString("pricingBasis", rateCard.PricingBasis);
        writer.WriteBoolean("gstConfigured", rateCard.GstConfigured);
        writer.WriteString("contentHash", rateCard.ContentHash);
        writer.WriteEndObject();
    }

    private static void WriteLegacyPricing(Utf8JsonWriter writer)
    {
        writer.WritePropertyName("pricing");
        writer.WriteStartObject();
        writer.WriteNull("currencyCode");
        writer.WriteNull("subtotal");
        writer.WriteNull("total");
        writer.WriteEndObject();
    }

    private static void WriteReasons(Utf8JsonWriter writer, IReadOnlyList<string> reasons)
    {
        writer.WritePropertyName("reasons");
        writer.WriteStartArray();
        foreach (string reason in OrderReasons(reasons))
            writer.WriteStringValue(reason);
        writer.WriteEndArray();
    }

    private static List<string> OrderReasons(IEnumerable<string> reasons) =>
        reasons.Distinct(StringComparer.Ordinal)
            .OrderBy(r => Array.IndexOf(AllowedReasons, r))
            .ToList();

    private static void RequireSchemaVersion(JsonElement root)
    {
        JsonElement element = RequireProperty(root, "schemaVersion");
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int schemaVersion) || schemaVersion != 1)
            throw new JsonException("Unsupported quote schemaVersion.");
    }

    private static JsonElement RequireProperty(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out JsonElement value))
            throw new JsonException($"Quote JSON is missing '{name}'.");
        return value;
    }

    private static string RequireString(JsonElement parent, string name)
    {
        JsonElement value = RequireProperty(parent, name);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new JsonException($"Quote JSON field '{name}' must be a non-empty string.");
        return value.GetString()!;
    }

    private static string? ReadNullableString(JsonElement parent, string name)
    {
        JsonElement value = RequireProperty(parent, name);
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String when string.IsNullOrWhiteSpace(value.GetString()) =>
                throw new JsonException($"Quote JSON field '{name}' must be null or a non-empty string."),
            JsonValueKind.String => value.GetString(),
            _ => throw new JsonException($"Quote JSON field '{name}' must be null or a string.")
        };
    }

    private static void RequireNull(JsonElement parent, string name)
    {
        JsonElement value = RequireProperty(parent, name);
        if (value.ValueKind != JsonValueKind.Null)
            throw new JsonException($"Quote JSON field '{name}' must be null.");
    }

    private static (string? RateCardId, string? RateCardVersion) ReadRequestedRateCard(JsonElement root)
    {
        JsonElement value = RequireProperty(root, "requestedRateCard");
        if (value.ValueKind == JsonValueKind.Null)
            return (null, null);
        if (value.ValueKind != JsonValueKind.Object)
            throw new JsonException("Quote field 'requestedRateCard' must be null or an object.");

        var names = value.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        bool legacy = LegacyRequestedRateCardProperties.All(n => names.Contains(n)) && names.Count == LegacyRequestedRateCardProperties.Length;
        bool resolved = ResolvedRequestedRateCardProperties.All(n => names.Contains(n)) && names.Count == ResolvedRequestedRateCardProperties.Length;
        if (!legacy && !resolved)
            throw new JsonException("Quote field 'requestedRateCard' has an unsupported shape.");

        string id = RequireString(value, "rateCardId");
        string version = RequireString(value, "rateCardVersion");
        string resolutionState = RequireString(value, "resolutionState");
        JsonElement attempted = RequireProperty(value, "resolutionAttempted");

        if (legacy)
        {
            if (resolutionState != "notResolvedInPhase2")
                throw new JsonException("Unsupported requested rate-card resolution state.");
            if (attempted.ValueKind != JsonValueKind.False)
                throw new JsonException("Requested rate-card resolutionAttempted must be false in Phase 2.");
        }
        else
        {
            if (resolutionState != "resolved")
                throw new JsonException("Unsupported requested rate-card resolution state.");
            if (attempted.ValueKind != JsonValueKind.True)
                throw new JsonException("Resolved requested rate-card resolutionAttempted must be true.");
        }

        return (id, version);
    }
}
