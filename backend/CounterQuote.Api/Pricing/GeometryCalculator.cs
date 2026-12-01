using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Pricing;

/// <summary>
/// Derives canonical geometry from inches-only shape dimensions.
/// The polygon order is the authority for edge and corner IDs.
/// Results are decimal values with no rounding; see <see cref="DesignRules"/>.
/// </summary>
public sealed class GeometryCalculator
{
    private const int SquareInchesPerSquareFoot = 144;
    private const int InchesPerFoot = 12;

    public static IReadOnlyList<string> EdgeIds(ShapeKind shape) => CanonicalIds("edge", shape);

    public static IReadOnlyList<string> CornerIds(ShapeKind shape) => CanonicalIds("corner", shape);

    public JobGeometry Calculate(IShapeDesign shape)
    {
        ArgumentNullException.ThrowIfNull(shape);

        IReadOnlyList<string> dimensionErrors = DesignRules.Validate(shape);
        if (dimensionErrors.Count > 0)
            throw new DesignValidationException(dimensionErrors);

        IReadOnlyList<PointIn> vertices = Vertices(shape);
        var edges = new List<EdgeGeometry>(vertices.Count);
        var corners = new List<CornerGeometry>(vertices.Count);

        for (int i = 0; i < vertices.Count; i++)
        {
            PointIn current = vertices[i];
            PointIn next = vertices[(i + 1) % vertices.Count];
            PointIn previous = vertices[(i - 1 + vertices.Count) % vertices.Count];

            decimal lengthIn = Math.Abs(next.X - current.X) + Math.Abs(next.Y - current.Y);
            edges.Add(new EdgeGeometry(
                $"edge-{i}",
                current,
                next,
                lengthIn,
                lengthIn / InchesPerFoot));

            corners.Add(new CornerGeometry(
                $"corner-{i}",
                current,
                ClassifyCorner(previous, current, next)));
        }

        decimal perimeterIn = edges.Sum(edge => edge.LengthIn);
        decimal areaSqIn = Math.Abs(ShoelaceAreaTwice(vertices)) / 2;

        return new JobGeometry(
            areaSqIn,
            areaSqIn / SquareInchesPerSquareFoot,
            perimeterIn,
            perimeterIn / InchesPerFoot,
            edges,
            corners);
    }

    private static IReadOnlyList<string> CanonicalIds(string prefix, ShapeKind shape) =>
        Enumerable.Range(0, VertexCount(shape))
            .Select(index => $"{prefix}-{index}")
            .ToArray();

    private static int VertexCount(ShapeKind shape) => shape switch
    {
        ShapeKind.Rectangle => 4,
        ShapeKind.LShape => 6,
        ShapeKind.UShape => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unsupported shape.")
    };

    private static IReadOnlyList<PointIn> Vertices(IShapeDesign shape) => shape switch
    {
        RectangleDesign rectangle => RectangleVertices(rectangle),
        LShapeDesign lShape => LShapeVertices(lShape),
        UShapeDesign uShape => UShapeVertices(uShape),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unsupported shape.")
    };

    private static IReadOnlyList<PointIn> RectangleVertices(RectangleDesign rectangle) =>
    [
        new(0, 0),
        new(rectangle.WidthIn, 0),
        new(rectangle.WidthIn, rectangle.DepthIn),
        new(0, rectangle.DepthIn)
    ];

    private static IReadOnlyList<PointIn> LShapeVertices(LShapeDesign shape)
    {
        decimal notchWidth = shape.NotchWidthIn;
        decimal notchDepth = shape.NotchDepthIn;

        return
        [
            new(notchWidth, 0),
            new(shape.OverallWidthIn, 0),
            new(shape.OverallWidthIn, shape.OverallDepthIn),
            new(0, shape.OverallDepthIn),
            new(0, notchDepth),
            new(notchWidth, notchDepth)
        ];
    }

    private static IReadOnlyList<PointIn> UShapeVertices(UShapeDesign shape)
    {
        decimal rightStart = shape.OverallWidthIn - shape.RightLegWidthIn;

        return
        [
            new(0, 0),
            new(shape.LeftLegWidthIn, 0),
            new(shape.LeftLegWidthIn, shape.OpeningDepthIn),
            new(rightStart, shape.OpeningDepthIn),
            new(rightStart, 0),
            new(shape.OverallWidthIn, 0),
            new(shape.OverallWidthIn, shape.OverallDepthIn),
            new(0, shape.OverallDepthIn)
        ];
    }

    private static decimal ShoelaceAreaTwice(IReadOnlyList<PointIn> vertices)
    {
        decimal sum = 0;

        for (int i = 0; i < vertices.Count; i++)
        {
            PointIn current = vertices[i];
            PointIn next = vertices[(i + 1) % vertices.Count];
            sum += (current.X * next.Y) - (current.Y * next.X);
        }

        return sum;
    }

    private static CornerClassification ClassifyCorner(PointIn previous, PointIn current, PointIn next)
    {
        decimal incomingX = current.X - previous.X;
        decimal incomingY = current.Y - previous.Y;
        decimal outgoingX = next.X - current.X;
        decimal outgoingY = next.Y - current.Y;

        decimal cross = (incomingX * outgoingY) - (incomingY * outgoingX);

        return cross switch
        {
            > 0 => CornerClassification.Convex,
            < 0 => CornerClassification.Concave,
            _ => throw new InvalidOperationException("A corner cannot be collinear in a supported shape.")
        };
    }
}
