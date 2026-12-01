using System.Text.Json;
using System.Text.Json.Serialization;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Pricing;

/// <summary>
/// Validates raw design JSON and strongly typed designs, then returns selections
/// in canonical polygon ID order. Derived geometry is never stored on the design.
/// </summary>
public sealed class DesignValidator
{
    private static readonly JsonSerializerOptions StrictJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private static readonly Dictionary<ShapeKind, string[]> RequiredDimensions = new()
    {
        [ShapeKind.Rectangle] = ["widthIn", "depthIn"],
        [ShapeKind.LShape] = ["overallWidthIn", "overallDepthIn", "legDepthIn", "legWidthIn"],
        [ShapeKind.UShape] = ["overallWidthIn", "overallDepthIn", "backDepthIn", "leftLegWidthIn", "rightLegWidthIn"]
    };

    private static readonly Dictionary<string, string[]> JsonEnumValues = new()
    {
        ["shape"] = ["rectangle", "lShape", "uShape"],
        ["role"] = ["wall", "none", "finish", "unclassified"],
        ["profileId"] = ["eased", "bullnose"],
        ["treatmentId"] = ["square", "rounded"]
    };

    public ValidatedDesign ValidateJson(string json)
    {
        if (json is null)
            throw new DesignValidationException("Design JSON is required.");

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new DesignValidationException($"Design JSON is malformed: {exception.Message}");
        }

        using (document)
        {
            RejectDuplicatePropertyNames(document.RootElement, "root");
            RejectHobFields(document.RootElement);
            ValidateJsonEnumValues(document.RootElement);
            ValidateJsonSinkCount(document.RootElement);
        }

        JobDesignInput? design;
        try
        {
            design = JsonSerializer.Deserialize<JobDesignInput>(json, StrictJsonOptions);
        }
        catch (JsonException exception)
        {
            throw new DesignValidationException(
                $"Design JSON contains an unknown field or an invalid value: {exception.Message}");
        }

        if (design is null)
            throw new DesignValidationException("Design is required.");

        return Validate(design);
    }

    public ValidatedDesign Validate(JobDesignInput design)
    {
        if (design is null)
            throw new DesignValidationException("Design is required.");

        var errors = new List<string>();

        ShapeKind? validShape = null;
        IShapeDesign? shapeData = null;

        if (design.Shape is null)
        {
            errors.Add("Shape is required.");
        }
        else if (!Enum.IsDefined(design.Shape.Value))
        {
            errors.Add($"Unsupported shape value '{(int)design.Shape.Value}'.");
        }
        else
        {
            validShape = design.Shape;
            shapeData = BuildShape(design.Shape.Value, design.Dimensions, errors);
        }

        IReadOnlyList<CanonicalEdgeSelection> edges =
            CanonicalizeEdges(design.Edges, validShape, errors);

        IReadOnlyList<CanonicalCornerSelection> corners =
            CanonicalizeCorners(design.Corners, validShape, errors);

        int sinkCutoutCount = ValidateSinkCutouts(design.SinkCutouts, errors);

        if (errors.Count > 0)
            throw new DesignValidationException(errors);

        return new ValidatedDesign(
            validShape!.Value,
            shapeData!,
            edges,
            corners,
            sinkCutoutCount);
    }

    private static void RejectDuplicatePropertyNames(JsonElement element, string path)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (!seen.Add(property.Name))
                        throw new DesignValidationException(
                            $"Duplicate JSON property '{property.Name}' at '{path}'.");

                    RejectDuplicatePropertyNames(property.Value, $"{path}.{property.Name}");
                }
                break;

            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    RejectDuplicatePropertyNames(item, $"{path}[{index}]");
                    index++;
                }
                break;
        }
    }

    private static void RejectHobFields(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (property.Name.Contains("hob", StringComparison.OrdinalIgnoreCase))
                        throw new DesignValidationException($"Hob-related field '{property.Name}' is not supported.");

                    RejectHobFields(property.Value);
                }

                break;

            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                    RejectHobFields(item);

                break;
        }
    }

    private static void ValidateJsonEnumValues(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return;

        ValidateJsonEnum("shape", root, "root.shape");

        if (root.TryGetProperty("edges", out JsonElement edges) &&
            edges.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement edge in edges.EnumerateArray())
            {
                string path = $"root.edges[{index}]";
                if (edge.ValueKind == JsonValueKind.Object)
                {
                    ValidateJsonEnum("role", edge, $"{path}.role");
                    ValidateJsonEnum("profileId", edge, $"{path}.profileId");
                }
                index++;
            }
        }

        if (root.TryGetProperty("corners", out JsonElement corners) &&
            corners.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement corner in corners.EnumerateArray())
            {
                string path = $"root.corners[{index}]";
                if (corner.ValueKind == JsonValueKind.Object)
                {
                    ValidateJsonEnum("role", corner, $"{path}.role");
                    ValidateJsonEnum("treatmentId", corner, $"{path}.treatmentId");
                }
                index++;
            }
        }
    }

    private static void ValidateJsonEnum(string propertyName, JsonElement parent, string path)
    {
        if (!parent.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        string[] allowed = JsonEnumValues[propertyName];
        string? text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        if (text is not null && allowed.Contains(text, StringComparer.Ordinal))
            return;

        string found = text is not null ? $"'{text}'" : value.GetRawText();
        throw new DesignValidationException(
            $"Field '{path}' must be one of: {string.Join(", ", allowed)}. Found {found}.");
    }

    private static void ValidateJsonSinkCount(JsonElement root)
    {
        if (!root.TryGetProperty("sinkCutouts", out JsonElement sinkCutouts) ||
            sinkCutouts.ValueKind != JsonValueKind.Object ||
            !sinkCutouts.TryGetProperty("count", out JsonElement count) ||
            count.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        if (count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out _))
            throw new DesignValidationException("Field 'root.sinkCutouts.count' must be an integer.");
    }

    private static IShapeDesign? BuildShape(
        ShapeKind shape,
        Dictionary<string, decimal>? dimensions,
        List<string> errors)
    {
        if (dimensions is null)
        {
            errors.Add("Dimensions are required.");
            return null;
        }

        string[] required = RequiredDimensions[shape];
        ValidateExactDimensionKeys(shape, dimensions, required, errors);

        if (required.Any(key => !dimensions.ContainsKey(key)))
            return null;

        IShapeDesign candidate = shape switch
        {
            ShapeKind.Rectangle => new RectangleDesign(dimensions["widthIn"], dimensions["depthIn"]),
            ShapeKind.LShape => new LShapeDesign(
                dimensions["overallWidthIn"],
                dimensions["overallDepthIn"],
                dimensions["legDepthIn"],
                dimensions["legWidthIn"]),
            ShapeKind.UShape => new UShapeDesign(
                dimensions["overallWidthIn"],
                dimensions["overallDepthIn"],
                dimensions["backDepthIn"],
                dimensions["leftLegWidthIn"],
                dimensions["rightLegWidthIn"]),
            _ => throw new DesignValidationException("Unsupported shape.")
        };

        int errorCountBefore = errors.Count;
        errors.AddRange(DesignRules.Validate(candidate));

        return errors.Count == errorCountBefore ? candidate : null;
    }

    private static void ValidateExactDimensionKeys(
        ShapeKind shape,
        Dictionary<string, decimal> dimensions,
        string[] required,
        List<string> errors)
    {
        var requiredSet = new HashSet<string>(required, StringComparer.Ordinal);

        foreach (string key in required)
        {
            if (!dimensions.ContainsKey(key))
                errors.Add($"{shape} dimensions are missing '{key}'.");
        }

        foreach (string key in dimensions.Keys)
        {
            if (!requiredSet.Contains(key))
                errors.Add($"Unexpected {shape} dimension '{key}'.");
        }
    }

    private static IReadOnlyList<CanonicalEdgeSelection> CanonicalizeEdges(
        List<EdgeSelectionInput>? edges,
        ShapeKind? shape,
        List<string> errors)
    {
        if (shape is null)
            return [];

        IReadOnlyList<string> expected = GeometryCalculator.EdgeIds(shape.Value);
        int errorCountBefore = errors.Count;
        ValidateIdSet(edges, expected, "edge", errors);

        if (errors.Count > errorCountBefore)
            return [];

        var byId = edges!.ToDictionary(edge => edge.Id!, StringComparer.Ordinal);
        var canonical = new List<CanonicalEdgeSelection>(expected.Count);

        foreach (string id in expected)
        {
            EdgeSelectionInput input = byId[id];

            if (input.Role is null)
                errors.Add($"Edge '{id}' requires a role.");
            else if (!Enum.IsDefined(input.Role.Value))
                errors.Add($"Edge '{id}' has unsupported role value '{(int)input.Role.Value}'.");

            if (input.ProfileId is not null && !Enum.IsDefined(input.ProfileId.Value))
                errors.Add($"Edge '{id}' has unsupported profile value '{(int)input.ProfileId.Value}'.");

            if (input.Role == EdgeRole.Finish && input.ProfileId is null)
                errors.Add($"Edge '{id}' with role 'finish' requires a profile.");

            canonical.Add(new CanonicalEdgeSelection(
                id,
                input.Role ?? EdgeRole.Unclassified,
                input.ProfileId));
        }

        return canonical;
    }

    private static IReadOnlyList<CanonicalCornerSelection> CanonicalizeCorners(
        List<CornerSelectionInput>? corners,
        ShapeKind? shape,
        List<string> errors)
    {
        if (shape is null)
            return [];

        IReadOnlyList<string> expected = GeometryCalculator.CornerIds(shape.Value);
        int errorCountBefore = errors.Count;
        ValidateIdSet(corners, expected, "corner", errors);

        if (errors.Count > errorCountBefore)
            return [];

        var byId = corners!.ToDictionary(corner => corner.Id!, StringComparer.Ordinal);
        var canonical = new List<CanonicalCornerSelection>(expected.Count);

        foreach (string id in expected)
        {
            CornerSelectionInput input = byId[id];

            if (input.Role is null)
                errors.Add($"Corner '{id}' requires a role.");
            else if (!Enum.IsDefined(input.Role.Value))
                errors.Add($"Corner '{id}' has unsupported role value '{(int)input.Role.Value}'.");

            if (input.TreatmentId is not null && !Enum.IsDefined(input.TreatmentId.Value))
                errors.Add($"Corner '{id}' has unsupported treatment value '{(int)input.TreatmentId.Value}'.");

            if (input.Role == CornerRole.Finish && input.TreatmentId is null)
                errors.Add($"Corner '{id}' with role 'finish' requires a treatment.");

            canonical.Add(new CanonicalCornerSelection(
                id,
                input.Role ?? CornerRole.Unclassified,
                input.TreatmentId));
        }

        return canonical;
    }

    private static void ValidateIdSet(
        List<EdgeSelectionInput>? selections,
        IReadOnlyList<string> expected,
        string label,
        List<string> errors)
    {
        ValidateIdSet(
            selections?.Select(selection => selection.Id).ToList(),
            expected,
            label,
            errors);
    }

    private static void ValidateIdSet(
        List<CornerSelectionInput>? selections,
        IReadOnlyList<string> expected,
        string label,
        List<string> errors)
    {
        ValidateIdSet(
            selections?.Select(selection => selection.Id).ToList(),
            expected,
            label,
            errors);
    }

    private static void ValidateIdSet(
        List<string?>? ids,
        IReadOnlyList<string> expected,
        string label,
        List<string> errors)
    {
        if (ids is null)
        {
            errors.Add($"{label} selections are required.");
            return;
        }

        for (int i = 0; i < ids.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(ids[i]))
                errors.Add($"A {label} selection at index {i} is missing an ID.");
        }

        List<string> nonEmptyIds = ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .ToList();

        foreach (IGrouping<string, string> duplicate in nonEmptyIds
                     .GroupBy(id => id, StringComparer.Ordinal)
                     .Where(group => group.Count() > 1))
        {
            errors.Add($"Duplicate {label} ID '{duplicate.Key}'.");
        }

        var expectedSet = new HashSet<string>(expected, StringComparer.Ordinal);
        foreach (string id in nonEmptyIds.Distinct(StringComparer.Ordinal))
        {
            if (!expectedSet.Contains(id))
                errors.Add($"Unexpected {label} ID '{id}'.");
        }

        var actualSet = new HashSet<string>(nonEmptyIds, StringComparer.Ordinal);
        foreach (string id in expected)
        {
            if (!actualSet.Contains(id))
                errors.Add($"Missing {label} ID '{id}'.");
        }
    }

    private static int ValidateSinkCutouts(SinkCutoutInput? sinkCutouts, List<string> errors)
    {
        if (sinkCutouts is null)
        {
            errors.Add("Sink cutouts are required.");
            return 0;
        }

        if (sinkCutouts.Count is null)
        {
            errors.Add("Sink cutout count is required.");
            return 0;
        }

        if (sinkCutouts.Count.Value < 0)
        {
            errors.Add("Sink cutout count must be a non-negative integer.");
            return 0;
        }

        return sinkCutouts.Count.Value;
    }
}
