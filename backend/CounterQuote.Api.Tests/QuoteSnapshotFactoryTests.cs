using System.Text.Json;
using System.Text.Json.Nodes;
using CounterQuote.Api.Pricing;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Tests;

public class QuoteSnapshotFactoryTests
{
    private readonly DesignValidator _validator = new();
    private readonly DesignPersistenceMapper _mapper;
    private readonly GeometryCalculator _geometry = new();
    private readonly QuoteFingerprintService _fingerprint = new();
    private readonly RateCardRegistry _rateCards = new();
    private readonly QuoteSnapshotFactory _factory;
    private readonly DateTime _now = new(2026, 11, 30, 12, 34, 56, DateTimeKind.Utc);

    public QuoteSnapshotFactoryTests()
    {
        _mapper = new DesignPersistenceMapper(_validator);
        _factory = new QuoteSnapshotFactory(_fingerprint);
    }

    [Fact]
    public void Complete_demo_snapshot_contains_geometry_pricing_and_no_gst()
    {
        string canonical = Create(TestFixtures.SimpleRectangle());
        ValidatedDesign design = _validator.ValidateJson(TestFixtures.SimpleRectangle());
        JobGeometry geometry = _geometry.Calculate(design.ShapeData);
        RateCard card = _rateCards.DefaultCard;

        QuoteComputationResult result = _factory.CreateForDesign(canonical, design, geometry, "Granite", card, _now);
        using JsonDocument quote = JsonDocument.Parse(result.Json);

        Assert.Equal("complete", String(quote.RootElement, "status"));
        Assert.Equal("demoEstimate", String(quote.RootElement, "estimateClass"));
        Assert.Equal("INR", result.CurrencyCode);
        Assert.Equal(12950.00m, result.TotalPrice);

        JsonElement pricing = quote.RootElement.GetProperty("pricing");
        Assert.Equal("INR", pricing.GetProperty("currencyCode").GetString());
        Assert.Equal(12950.00m, pricing.GetProperty("total").GetDecimal());
        Assert.False(pricing.GetProperty("gstConfigured").GetBoolean());
        Assert.True(pricing.GetProperty("isDemo").GetBoolean());
        Assert.False(quote.RootElement.TryGetProperty("gst", out _));

        JsonElement requested = quote.RootElement.GetProperty("requestedRateCard");
        Assert.Equal("bengaluru-demo", requested.GetProperty("rateCardId").GetString());
        Assert.Equal("1", requested.GetProperty("rateCardVersion").GetString());
        Assert.Equal("resolved", requested.GetProperty("resolutionState").GetString());
        Assert.True(requested.GetProperty("isDemo").GetBoolean());
    }

    [Fact]
    public void Unclassified_edge_prevents_complete_quote()
    {
        string designJson = TestFixtures.SimpleRectangle();
        var node = JsonNode.Parse(designJson)!;
        node["edges"]![0]!["role"] = "unclassified";
        node["edges"]![0]!["profileId"] = null;
        string json = node.ToJsonString();

        QuoteComputationResult result = CreateQuote(json);
        using JsonDocument quote = JsonDocument.Parse(result.Json);

        Assert.Equal("incomplete", String(quote.RootElement, "status"));
        Assert.Null(result.TotalPrice);
        Assert.Contains("unclassifiedEdges", Reasons(quote.RootElement));
        Assert.Equal(JsonValueKind.Null, quote.RootElement.GetProperty("pricing").GetProperty("total").ValueKind);
    }

    [Fact]
    public void Draft_metadata_has_no_fingerprint_or_geometry()
    {
        string quoteJson = _factory.CreateDraft(_now);
        using JsonDocument quote = JsonDocument.Parse(quoteJson);

        Assert.Equal("draft", String(quote.RootElement, "status"));
        Assert.Equal("notApplicable", String(quote.RootElement, "estimateClass"));
        Assert.Equal(JsonValueKind.Null, quote.RootElement.GetProperty("fingerprint").ValueKind);
        Assert.Equal(JsonValueKind.Null, quote.RootElement.GetProperty("geometry").ValueKind);
        Assert.Empty(Reasons(quote.RootElement));
    }

    [Fact]
    public void Stored_complete_quote_metadata_round_trips()
    {
        QuoteComputationResult result = CreateQuote(TestFixtures.SimpleRectangle(finishCorner: true));
        Assert.True(_factory.TryReadMetadata(result.Json, out QuoteMetadata metadata, out string? error));
        Assert.Null(error);
        Assert.Equal("complete", metadata.Status);
        Assert.Equal(RateCardRegistry.DemoRateCardId, metadata.RateCardId);
        Assert.Equal(RateCardRegistry.DemoRateCardVersion, metadata.RateCardVersion);
        Assert.Empty(metadata.Reasons);
    }

    [Fact]
    public void Stored_quote_with_invalid_reason_is_rejected()
    {
        QuoteComputationResult result = CreateQuote(TestFixtures.SimpleRectangle());
        string quoteJson = MutateQuote(result.Json, quote => quote["reasons"] = new JsonArray("notApprovedInPhase2"));

        Assert.False(_factory.TryReadMetadata(quoteJson, out _, out string? error));
        Assert.Contains("reason", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Stored_quote_with_unknown_property_is_rejected()
    {
        QuoteComputationResult result = CreateQuote(TestFixtures.SimpleRectangle());
        string quoteJson = MutateQuote(result.Json, quote => quote["unexpected"] = 1);

        Assert.False(_factory.TryReadMetadata(quoteJson, out _, out string? error));
        Assert.Contains("Unexpected quote property", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Stored_quote_with_duplicate_property_is_rejected()
    {
        QuoteComputationResult result = CreateQuote(TestFixtures.SimpleRectangle());
        string quoteJson = result.Json.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1", StringComparison.Ordinal);

        Assert.False(_factory.TryReadMetadata(quoteJson, out _, out string? error));
        Assert.Contains("Duplicate", error, StringComparison.Ordinal);
    }

    private string Create(string designJson) => _mapper.Serialize(_validator.ValidateJson(designJson));

    private QuoteComputationResult CreateQuote(string designJson)
    {
        string canonical = Create(designJson);
        ValidatedDesign design = _validator.ValidateJson(designJson);
        JobGeometry geometry = _geometry.Calculate(design.ShapeData);
        return _factory.CreateForDesign(canonical, design, geometry, "Granite", _rateCards.DefaultCard, _now);
    }

    private static string String(JsonElement root, string name) => root.GetProperty(name).GetString()!;
    private static string[] Reasons(JsonElement root) => root.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()!).ToArray();
    private static string MutateQuote(string quoteJson, Action<JsonObject> mutate)
    {
        JsonNode node = JsonNode.Parse(quoteJson)!;
        mutate(node.AsObject());
        return node.ToJsonString();
    }
}
