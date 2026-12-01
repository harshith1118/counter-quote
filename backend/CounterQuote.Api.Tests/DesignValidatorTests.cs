using System.Text.Json;
using System.Text.Json.Serialization;
using CounterQuote.Api.Pricing;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Tests;

public class DesignValidatorTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly DesignValidator _validator = new();

    [Fact]
    public void Valid_design_is_accepted()
    {
        ValidatedDesign result = _validator.Validate(ValidDesign());

        Assert.Equal(ShapeKind.UShape, result.Shape);
        Assert.IsType<UShapeDesign>(result.ShapeData);
        Assert.Equal(8, result.Edges.Count);
        Assert.Equal(8, result.Corners.Count);
        Assert.Equal(0, result.SinkCutoutCount);
    }

    [Fact]
    public void Selections_are_returned_in_canonical_order()
    {
        JobDesignInput design = ValidDesign(ShapeKind.LShape);
        design.Edges!.Reverse();
        design.Corners!.Reverse();

        ValidatedDesign result = _validator.Validate(design);

        Assert.Equal(
            new[] { "edge-0", "edge-1", "edge-2", "edge-3", "edge-4", "edge-5" },
            result.Edges.Select(edge => edge.Id));

        Assert.Equal(
            new[] { "corner-0", "corner-1", "corner-2", "corner-3", "corner-4", "corner-5" },
            result.Corners.Select(corner => corner.Id));
    }

    [Fact]
    public void Canonical_order_preserves_each_selection_value()
    {
        JobDesignInput design = ValidDesign(ShapeKind.Rectangle);

        design.Edges = new List<EdgeSelectionInput>
        {
            new() { Id = "edge-3", Role = EdgeRole.Finish, ProfileId = EdgeProfile.Bullnose },
            new() { Id = "edge-1", Role = EdgeRole.Wall },
            new() { Id = "edge-0", Role = EdgeRole.None },
            new() { Id = "edge-2", Role = EdgeRole.Unclassified }
        };

        design.Corners = new List<CornerSelectionInput>
        {
            new() { Id = "corner-2", Role = CornerRole.Finish, TreatmentId = CornerTreatment.Rounded },
            new() { Id = "corner-0", Role = CornerRole.None },
            new() { Id = "corner-3", Role = CornerRole.Unclassified },
            new() { Id = "corner-1", Role = CornerRole.Wall }
        };

        ValidatedDesign result = _validator.Validate(design);

        Assert.Equal(new[] { "edge-0", "edge-1", "edge-2", "edge-3" }, result.Edges.Select(edge => edge.Id));
        Assert.Equal(EdgeRole.None, result.Edges[0].Role);
        Assert.Equal(EdgeRole.Wall, result.Edges[1].Role);
        Assert.Equal(EdgeRole.Unclassified, result.Edges[2].Role);
        Assert.Equal(EdgeRole.Finish, result.Edges[3].Role);
        Assert.Equal(EdgeProfile.Bullnose, result.Edges[3].ProfileId!.Value);

        Assert.Equal(new[] { "corner-0", "corner-1", "corner-2", "corner-3" }, result.Corners.Select(corner => corner.Id));
        Assert.Equal(CornerRole.None, result.Corners[0].Role);
        Assert.Equal(CornerRole.Wall, result.Corners[1].Role);
        Assert.Equal(CornerRole.Finish, result.Corners[2].Role);
        Assert.Equal(CornerTreatment.Rounded, result.Corners[2].TreatmentId!.Value);
        Assert.Equal(CornerRole.Unclassified, result.Corners[3].Role);
    }

    [Fact]
    public void Missing_edge_id_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Edges!.RemoveAt(2);

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Missing edge ID 'edge-2'", exception.Message);
    }

    [Fact]
    public void Duplicate_edge_id_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Edges![1].Id = "edge-0";

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Duplicate edge ID 'edge-0'", exception.Message);
        Assert.Contains("Missing edge ID 'edge-1'", exception.Message);
    }

    [Fact]
    public void Duplicate_corner_id_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Corners![1].Id = "corner-0";

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Duplicate corner ID 'corner-0'", exception.Message);
        Assert.Contains("Missing corner ID 'corner-1'", exception.Message);
    }

    [Fact]
    public void Missing_corner_id_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Corners!.RemoveAt(2);

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Missing corner ID 'corner-2'", exception.Message);
    }

    [Fact]
    public void Missing_edges_are_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Edges = null;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("edge selections are required", exception.Message);
    }

    [Fact]
    public void Missing_corners_are_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Corners = null;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("corner selections are required", exception.Message);
    }

    [Fact]
    public void Unexpected_edge_id_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Edges![0].Id = "edge-8";

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Unexpected edge ID 'edge-8'", exception.Message);
        Assert.Contains("Missing edge ID 'edge-0'", exception.Message);
    }

    [Fact]
    public void Unexpected_corner_id_is_rejected()
    {
        JobDesignInput design = ValidDesign(ShapeKind.Rectangle);
        design.Corners![0].Id = "corner-4";

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Unexpected corner ID 'corner-4'", exception.Message);
        Assert.Contains("Missing corner ID 'corner-0'", exception.Message);
    }

    [Fact]
    public void Zero_width_is_rejected()
    {
        JobDesignInput design = ValidDesign(ShapeKind.Rectangle);
        design.Dimensions!["widthIn"] = 0m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("widthIn must be greater than zero", exception.Message);
    }

    [Fact]
    public void Negative_dimension_is_rejected()
    {
        JobDesignInput design = ValidDesign(ShapeKind.Rectangle);
        design.Dimensions!["depthIn"] = -1m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("depthIn must be greater than zero", exception.Message);
    }

    [Fact]
    public void Missing_dimension_is_rejected()
    {
        JobDesignInput design = ValidDesign(ShapeKind.Rectangle);
        design.Dimensions!.Remove("depthIn");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Rectangle dimensions are missing 'depthIn'", exception.Message);
    }

    [Fact]
    public void Invalid_shape_value_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Shape = (ShapeKind)99;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Unsupported shape value '99'", exception.Message);
    }

    [Fact]
    public void Invalid_typed_edge_role_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Edges![0].Role = (EdgeRole)99;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Edge 'edge-0' has unsupported role value '99'", exception.Message);
    }

    [Fact]
    public void Invalid_typed_edge_profile_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Edges![0].Role = EdgeRole.Finish;
        design.Edges[0].ProfileId = (EdgeProfile)99;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Edge 'edge-0' has unsupported profile value '99'", exception.Message);
    }

    [Fact]
    public void Invalid_typed_corner_treatment_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Corners![0].TreatmentId = (CornerTreatment)99;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Corner 'corner-0' has unsupported treatment value '99'", exception.Message);
    }

    [Fact]
    public void L_shape_leg_width_must_fit_inside_overall_width()
    {
        JobDesignInput design = ValidDesign(ShapeKind.LShape);
        design.Dimensions!["legWidthIn"] = 84m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("legWidthIn must be less than overallWidthIn", exception.Message);
    }

    [Fact]
    public void L_shape_leg_depth_must_fit_inside_overall_depth()
    {
        JobDesignInput design = ValidDesign(ShapeKind.LShape);
        design.Dimensions!["legDepthIn"] = 60m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("legDepthIn must be less than overallDepthIn", exception.Message);
    }

    [Fact]
    public void U_shape_leg_widths_must_fit_inside_overall_width()
    {
        JobDesignInput design = ValidDesign();
        design.Dimensions!["rightLegWidthIn"] = 72m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("leftLegWidthIn plus rightLegWidthIn must be less than overallWidthIn", exception.Message);
    }

    [Fact]
    public void U_shape_right_leg_must_fit_inside_overall_width()
    {
        JobDesignInput design = ValidDesign();
        design.Dimensions!["rightLegWidthIn"] = 96m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("rightLegWidthIn must be less than overallWidthIn", exception.Message);
    }

    [Fact]
    public void U_shape_back_depth_must_fit_inside_overall_depth()
    {
        JobDesignInput design = ValidDesign();
        design.Dimensions!["backDepthIn"] = 60m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("backDepthIn must be less than overallDepthIn", exception.Message);
    }

    [Fact]
    public void Finish_edge_requires_a_profile()
    {
        JobDesignInput design = ValidDesign();
        design.Edges![0].Role = EdgeRole.Finish;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Edge 'edge-0' with role 'finish' requires a profile", exception.Message);
    }

    [Fact]
    public void Finish_corner_requires_a_treatment()
    {
        JobDesignInput design = ValidDesign();
        design.Corners![0].Role = CornerRole.Finish;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Corner 'corner-0' with role 'finish' requires a treatment", exception.Message);
    }

    [Fact]
    public void Approved_profile_and_treatment_vocabulary_is_accepted()
    {
        JobDesignInput design = ValidDesign();
        design.Edges![0].Role = EdgeRole.Finish;
        design.Edges[0].ProfileId = EdgeProfile.Bullnose;
        design.Corners![0].Role = CornerRole.Finish;
        design.Corners[0].TreatmentId = CornerTreatment.Rounded;

        ValidatedDesign result = _validator.Validate(design);

        Assert.Equal(EdgeProfile.Bullnose, result.Edges[0].ProfileId);
        Assert.Equal(CornerTreatment.Rounded, result.Corners[0].TreatmentId);
    }

    [Fact]
    public void Negative_sink_count_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.SinkCutouts!.Count = -1;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Sink cutout count must be a non-negative integer", exception.Message);
    }

    [Fact]
    public void Missing_sink_cutouts_are_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.SinkCutouts = null;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Sink cutouts are required", exception.Message);
    }

    [Fact]
    public void Null_sink_count_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.SinkCutouts!.Count = null;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Sink cutout count is required", exception.Message);
    }

    [Fact]
    public void Unexpected_dimension_key_is_rejected()
    {
        JobDesignInput design = ValidDesign();
        design.Dimensions!["wastePercent"] = 10m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.Validate(design));

        Assert.Contains("Unexpected UShape dimension 'wastePercent'", exception.Message);
    }

    [Fact]
    public void Maximum_dimension_is_accepted_and_larger_dimension_is_rejected()
    {
        decimal maximum = DesignRules.MaximumDimensionIn;

        JobDesignInput atMaximum = ValidDesign(ShapeKind.Rectangle);
        atMaximum.Dimensions!["widthIn"] = maximum;
        atMaximum.Dimensions["depthIn"] = maximum;

        ValidatedDesign result = _validator.Validate(atMaximum);
        RectangleDesign rectangle = Assert.IsType<RectangleDesign>(result.ShapeData);
        Assert.Equal(maximum, rectangle.WidthIn);
        Assert.Equal(maximum, rectangle.DepthIn);

        JobDesignInput aboveMaximum = ValidDesign(ShapeKind.Rectangle);
        aboveMaximum.Dimensions!["widthIn"] = maximum + 0.01m;

        DesignValidationException exception = Assert.Throws<DesignValidationException>(
            () => _validator.Validate(aboveMaximum));

        Assert.Contains($"widthIn must not exceed {maximum} inches", exception.Message);
    }

    [Fact]
    public void Fractional_dimension_is_preserved_without_rounding()
    {
        JobDesignInput design = ValidDesign(ShapeKind.Rectangle);
        design.Dimensions!["widthIn"] = 10.125m;
        design.Dimensions["depthIn"] = 4.5m;

        ValidatedDesign result = _validator.Validate(design);
        RectangleDesign rectangle = Assert.IsType<RectangleDesign>(result.ShapeData);

        Assert.Equal(10.125m, rectangle.WidthIn);
        Assert.Equal(4.5m, rectangle.DepthIn);
    }

    [Fact]
    public void Unknown_top_level_field_is_rejected()
    {
        string json = ValidJson().Replace("\"sinkCutouts\":", "\"total\":100,\"sinkCutouts\":");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("unknown field", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_nested_edge_field_is_rejected()
    {
        string json = ValidJson().Replace(
            "\"id\":\"edge-0\"",
            "\"id\":\"edge-0\",\"pricingRate\":100");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("unknown field", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Hob_related_field_is_rejected()
    {
        string json = ValidJson().Replace("\"sinkCutouts\":", "\"hobCutouts\":[],\"sinkCutouts\":");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Hob-related field 'hobCutouts'", exception.Message);
    }

    [Fact]
    public void Nested_hob_field_is_rejected()
    {
        string json = ValidJson().Replace(
            "\"id\":\"edge-0\"",
            "\"id\":\"edge-0\",\"hobNotes\":\"none\"");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Hob-related field 'hobNotes'", exception.Message);
    }

    [Fact]
    public void Duplicate_json_property_is_rejected()
    {
        string json = ValidJson().Replace(
            "\"sinkCutouts\":",
            "\"customerName\":\"A\",\"customerName\":\"B\",\"sinkCutouts\":");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Duplicate JSON property 'customerName' at 'root'", exception.Message);
    }

    [Fact]
    public void Duplicate_nested_json_property_is_rejected()
    {
        string json = ValidJson().Replace(
            "\"id\":\"edge-0\"",
            "\"id\":\"edge-0\",\"id\":\"edge-0\"");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Duplicate JSON property 'id' at 'root.edges[0]'", exception.Message);
    }

    [Fact]
    public void Unknown_edge_profile_is_rejected()
    {
        string json = ValidJson().Replace("\"profileId\":null", "\"profileId\":\"ogee\"");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Field 'root.edges[0].profileId' must be one of: eased, bullnose", exception.Message);
    }

    [Fact]
    public void Unknown_corner_treatment_is_rejected()
    {
        string json = ValidJson().Replace("\"treatmentId\":null", "\"treatmentId\":\"chamfer\"");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Field 'root.corners[0].treatmentId' must be one of: square, rounded", exception.Message);
    }

    [Fact]
    public void Invalid_json_enum_value_has_a_specific_message()
    {
        string json = ValidJson().Replace("\"role\":\"none\"", "\"role\":\"polished\"");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Field 'root.edges[0].role' must be one of: wall, none, finish, unclassified", exception.Message);
    }

    [Fact]
    public void Numeric_json_enum_value_has_a_specific_message()
    {
        string json = ValidJson().Replace("\"treatmentId\":null", "\"treatmentId\":0");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Field 'root.corners[0].treatmentId' must be one of: square, rounded", exception.Message);
    }

    [Fact]
    public void Malformed_json_is_distinguished_from_invalid_enum()
    {
        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson("{"));

        Assert.Contains("Design JSON is malformed", exception.Message);
        Assert.DoesNotContain("must be one of", exception.Message);
    }

    [Fact]
    public void Non_integer_sink_count_is_rejected()
    {
        string json = ValidJson().Replace("\"count\":0", "\"count\":1.5");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(json));

        Assert.Contains("Field 'root.sinkCutouts.count' must be an integer", exception.Message);
    }

    private static JobDesignInput ValidDesign(ShapeKind shape = ShapeKind.UShape)
    {
        int count = shape switch
        {
            ShapeKind.Rectangle => 4,
            ShapeKind.LShape => 6,
            ShapeKind.UShape => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

        return new JobDesignInput
        {
            Shape = shape,
            Dimensions = DimensionsFor(shape),
            Edges = Enumerable.Range(0, count)
                .Select(index => new EdgeSelectionInput { Id = $"edge-{index}", Role = EdgeRole.None })
                .ToList(),
            Corners = Enumerable.Range(0, count)
                .Select(index => new CornerSelectionInput { Id = $"corner-{index}", Role = CornerRole.None })
                .ToList(),
            SinkCutouts = new SinkCutoutInput { Count = 0 }
        };
    }

    private static Dictionary<string, decimal> DimensionsFor(ShapeKind shape) => shape switch
    {
        ShapeKind.Rectangle => new Dictionary<string, decimal>
        {
            ["widthIn"] = 12m,
            ["depthIn"] = 12m
        },
        ShapeKind.LShape => new Dictionary<string, decimal>
        {
            ["overallWidthIn"] = 84m,
            ["overallDepthIn"] = 60m,
            ["legDepthIn"] = 24m,
            ["legWidthIn"] = 30m
        },
        ShapeKind.UShape => new Dictionary<string, decimal>
        {
            ["overallWidthIn"] = 96m,
            ["overallDepthIn"] = 60m,
            ["backDepthIn"] = 24m,
            ["leftLegWidthIn"] = 24m,
            ["rightLegWidthIn"] = 24m
        },
        _ => throw new ArgumentOutOfRangeException(nameof(shape))
    };

    private static string ValidJson() => JsonSerializer.Serialize(ValidDesign(), SerializerOptions);
}
