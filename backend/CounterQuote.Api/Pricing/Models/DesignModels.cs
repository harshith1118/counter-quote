namespace CounterQuote.Api.Pricing.Models;

public enum ShapeKind
{
    Rectangle,
    LShape,
    UShape
}

public enum EdgeRole
{
    Wall,
    None,
    Finish,
    Unclassified
}

public enum EdgeProfile
{
    Eased,
    Bullnose
}

public enum CornerRole
{
    Wall,
    None,
    Finish,
    Unclassified
}

public enum CornerTreatment
{
    Square,
    Rounded
}

public enum CornerClassification
{
    Convex,
    Concave
}

public sealed class JobDesignInput
{
    public ShapeKind? Shape { get; set; }

    public Dictionary<string, decimal>? Dimensions { get; set; }

    public List<EdgeSelectionInput>? Edges { get; set; }

    public List<CornerSelectionInput>? Corners { get; set; }

    public SinkCutoutInput? SinkCutouts { get; set; }
}

public sealed class EdgeSelectionInput
{
    public string? Id { get; set; }

    public EdgeRole? Role { get; set; }

    public EdgeProfile? ProfileId { get; set; }
}

public sealed class CornerSelectionInput
{
    public string? Id { get; set; }

    public CornerRole? Role { get; set; }

    public CornerTreatment? TreatmentId { get; set; }
}

public sealed class SinkCutoutInput
{
    public int? Count { get; set; }
}

public sealed record CanonicalEdgeSelection(string Id, EdgeRole Role, EdgeProfile? ProfileId);

public sealed record CanonicalCornerSelection(string Id, CornerRole Role, CornerTreatment? TreatmentId);

public interface IShapeDesign
{
    ShapeKind Shape { get; }
}

public sealed record RectangleDesign(decimal WidthIn, decimal DepthIn) : IShapeDesign
{
    public ShapeKind Shape => ShapeKind.Rectangle;
}

public sealed record LShapeDesign(
    decimal OverallWidthIn,
    decimal OverallDepthIn,
    decimal LegDepthIn,
    decimal LegWidthIn) : IShapeDesign
{
    public ShapeKind Shape => ShapeKind.LShape;

    public decimal NotchWidthIn => OverallWidthIn - LegWidthIn;

    public decimal NotchDepthIn => OverallDepthIn - LegDepthIn;
}

public sealed record UShapeDesign(
    decimal OverallWidthIn,
    decimal OverallDepthIn,
    decimal BackDepthIn,
    decimal LeftLegWidthIn,
    decimal RightLegWidthIn) : IShapeDesign
{
    public ShapeKind Shape => ShapeKind.UShape;

    public decimal OpeningDepthIn => OverallDepthIn - BackDepthIn;

    public decimal OpeningWidthIn => OverallWidthIn - LeftLegWidthIn - RightLegWidthIn;
}

public sealed record ValidatedDesign(
    ShapeKind Shape,
    IShapeDesign ShapeData,
    IReadOnlyList<CanonicalEdgeSelection> Edges,
    IReadOnlyList<CanonicalCornerSelection> Corners,
    int SinkCutoutCount);

public sealed record PointIn(decimal X, decimal Y);

public sealed record EdgeGeometry(
    string Id,
    PointIn Start,
    PointIn End,
    decimal LengthIn,
    decimal LengthRunningFt);

public sealed record CornerGeometry(
    string Id,
    PointIn Point,
    CornerClassification Classification);

public sealed record JobGeometry(
    decimal AreaSqIn,
    decimal AreaSqFt,
    decimal PerimeterIn,
    decimal PerimeterRunningFt,
    IReadOnlyList<EdgeGeometry> Edges,
    IReadOnlyList<CornerGeometry> Corners);

public sealed class DesignValidationException : Exception
{
    public DesignValidationException(IReadOnlyList<string> errors)
        : base(string.Join(" ", errors))
    {
        Errors = errors;
    }

    public DesignValidationException(string error)
        : this([error])
    {
    }

    public IReadOnlyList<string> Errors { get; }
}
