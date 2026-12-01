using CounterQuote.Api.Pricing;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Tests;

public class GeometryCalculatorTests
{
    private readonly GeometryCalculator _calculator = new();

    [Fact]
    public void Rectangle_geometry_uses_canonical_ids_and_inches()
    {
        JobGeometry geometry = _calculator.Calculate(new RectangleDesign(12m, 12m));

        Assert.Equal(144m, geometry.AreaSqIn);
        Assert.Equal(1m, geometry.AreaSqFt);
        Assert.Equal(48m, geometry.PerimeterIn);
        Assert.Equal(4m, geometry.PerimeterRunningFt);

        Assert.Equal(
            new[] { "edge-0", "edge-1", "edge-2", "edge-3" },
            geometry.Edges.Select(edge => edge.Id));

        Assert.Equal(
            new[] { "corner-0", "corner-1", "corner-2", "corner-3" },
            geometry.Corners.Select(corner => corner.Id));

        Assert.All(geometry.Edges, edge => Assert.Equal(1m, edge.LengthRunningFt));
        Assert.All(geometry.Corners, corner => Assert.Equal(CornerClassification.Convex, corner.Classification));
    }

    [Fact]
    public void Non_square_rectangle_uses_width_and_depth_in_correct_edges()
    {
        JobGeometry geometry = _calculator.Calculate(new RectangleDesign(96m, 36m));

        Assert.Equal(3456m, geometry.AreaSqIn);
        Assert.Equal(24m, geometry.AreaSqFt);
        Assert.Equal(264m, geometry.PerimeterIn);
        Assert.Equal(22m, geometry.PerimeterRunningFt);

        Assert.Equal(
            new[] { 8m, 3m, 8m, 3m },
            geometry.Edges.Select(edge => edge.LengthRunningFt));

        AssertVertices(
            geometry,
            new PointIn(0, 0),
            new PointIn(96, 0),
            new PointIn(96, 36),
            new PointIn(0, 36));
    }

    [Fact]
    public void Rectangle_vertex_coordinates_follow_approved_order()
    {
        JobGeometry geometry = _calculator.Calculate(new RectangleDesign(96m, 36m));

        AssertVertices(
            geometry,
            new PointIn(0, 0),
            new PointIn(96, 0),
            new PointIn(96, 36),
            new PointIn(0, 36));
    }

    [Fact]
    public void L_shape_example_produces_expected_measurements_and_ids()
    {
        var shape = new LShapeDesign(
            OverallWidthIn: 84m,
            OverallDepthIn: 60m,
            LegDepthIn: 24m,
            LegWidthIn: 30m);

        Assert.Equal(54m, shape.NotchWidthIn);
        Assert.Equal(36m, shape.NotchDepthIn);

        JobGeometry geometry = _calculator.Calculate(shape);

        Assert.Equal(3096m, geometry.AreaSqIn);
        Assert.Equal(21.5m, geometry.AreaSqFt);
        Assert.Equal(288m, geometry.PerimeterIn);
        Assert.Equal(24m, geometry.PerimeterRunningFt);

        Assert.Equal(
            new[] { "edge-0", "edge-1", "edge-2", "edge-3", "edge-4", "edge-5" },
            geometry.Edges.Select(edge => edge.Id));

        Assert.Equal(
            new[] { 2.5m, 5m, 7m, 2m, 4.5m, 3m },
            geometry.Edges.Select(edge => edge.LengthRunningFt));

        Assert.Equal(
            new[] { "corner-0", "corner-1", "corner-2", "corner-3", "corner-4", "corner-5" },
            geometry.Corners.Select(corner => corner.Id));

        Assert.Equal(
            CornerClassification.Concave,
            geometry.Corners.Single(corner => corner.Id == "corner-5").Classification);

        Assert.Equal(5, geometry.Corners.Count(corner => corner.Classification == CornerClassification.Convex));
        Assert.Equal(1, geometry.Corners.Count(corner => corner.Classification == CornerClassification.Concave));
    }

    [Fact]
    public void L_shape_vertex_coordinates_follow_approved_order()
    {
        JobGeometry geometry = _calculator.Calculate(new LShapeDesign(84m, 60m, 24m, 30m));

        AssertVertices(
            geometry,
            new PointIn(54, 0),
            new PointIn(84, 0),
            new PointIn(84, 60),
            new PointIn(0, 60),
            new PointIn(0, 36),
            new PointIn(54, 36));
    }

    [Fact]
    public void U_shape_example_produces_expected_measurements_and_ids()
    {
        var shape = new UShapeDesign(
            OverallWidthIn: 96m,
            OverallDepthIn: 60m,
            BackDepthIn: 24m,
            LeftLegWidthIn: 24m,
            RightLegWidthIn: 24m);

        Assert.Equal(36m, shape.OpeningDepthIn);
        Assert.Equal(48m, shape.OpeningWidthIn);

        JobGeometry geometry = _calculator.Calculate(shape);

        Assert.Equal(4032m, geometry.AreaSqIn);
        Assert.Equal(28m, geometry.AreaSqFt);
        Assert.Equal(384m, geometry.PerimeterIn);
        Assert.Equal(32m, geometry.PerimeterRunningFt);

        Assert.Equal(
            new[] { "edge-0", "edge-1", "edge-2", "edge-3", "edge-4", "edge-5", "edge-6", "edge-7" },
            geometry.Edges.Select(edge => edge.Id));

        Assert.Equal(
            new[] { 2m, 3m, 4m, 3m, 2m, 5m, 8m, 5m },
            geometry.Edges.Select(edge => edge.LengthRunningFt));

        Assert.Equal(
            new[] { "corner-0", "corner-1", "corner-2", "corner-3", "corner-4", "corner-5", "corner-6", "corner-7" },
            geometry.Corners.Select(corner => corner.Id));

        Assert.Equal(
            CornerClassification.Concave,
            geometry.Corners.Single(corner => corner.Id == "corner-2").Classification);

        Assert.Equal(
            CornerClassification.Concave,
            geometry.Corners.Single(corner => corner.Id == "corner-3").Classification);

        Assert.Equal(6, geometry.Corners.Count(corner => corner.Classification == CornerClassification.Convex));
        Assert.Equal(2, geometry.Corners.Count(corner => corner.Classification == CornerClassification.Concave));
    }

    [Fact]
    public void U_shape_vertex_coordinates_follow_approved_order()
    {
        JobGeometry geometry = _calculator.Calculate(new UShapeDesign(96m, 60m, 24m, 24m, 24m));

        AssertVertices(
            geometry,
            new PointIn(0, 0),
            new PointIn(24, 0),
            new PointIn(24, 36),
            new PointIn(72, 36),
            new PointIn(72, 0),
            new PointIn(96, 0),
            new PointIn(96, 60),
            new PointIn(0, 60));
    }

    [Fact]
    public void Asymmetric_U_shape_uses_right_leg_for_opening_position()
    {
        var shape = new UShapeDesign(
            OverallWidthIn: 120m,
            OverallDepthIn: 72m,
            BackDepthIn: 24m,
            LeftLegWidthIn: 30m,
            RightLegWidthIn: 18m);

        Assert.Equal(48m, shape.OpeningDepthIn);
        Assert.Equal(72m, shape.OpeningWidthIn);

        JobGeometry geometry = _calculator.Calculate(shape);

        Assert.Equal(5184m, geometry.AreaSqIn);
        Assert.Equal(36m, geometry.AreaSqFt);
        Assert.Equal(480m, geometry.PerimeterIn);
        Assert.Equal(40m, geometry.PerimeterRunningFt);

        Assert.Equal(
            new[] { 2.5m, 4m, 6m, 4m, 1.5m, 6m, 10m, 6m },
            geometry.Edges.Select(edge => edge.LengthRunningFt));

        AssertVertices(
            geometry,
            new PointIn(0, 0),
            new PointIn(30, 0),
            new PointIn(30, 48),
            new PointIn(102, 48),
            new PointIn(102, 0),
            new PointIn(120, 0),
            new PointIn(120, 72),
            new PointIn(0, 72));

        Assert.Equal(
            CornerClassification.Concave,
            geometry.Corners.Single(corner => corner.Id == "corner-2").Classification);

        Assert.Equal(
            CornerClassification.Concave,
            geometry.Corners.Single(corner => corner.Id == "corner-3").Classification);
    }

    [Fact]
    public void Canonical_ids_are_generated_from_shape_kind()
    {
        Assert.Equal(new[] { "edge-0", "edge-1", "edge-2" }, GeometryCalculator.EdgeIds(ShapeKind.Rectangle).Take(3));
        Assert.Equal(new[] { "corner-0", "corner-1", "corner-2" }, GeometryCalculator.CornerIds(ShapeKind.Rectangle).Take(3));
        Assert.Equal(6, GeometryCalculator.EdgeIds(ShapeKind.LShape).Count);
        Assert.Equal(6, GeometryCalculator.CornerIds(ShapeKind.LShape).Count);
        Assert.Equal(8, GeometryCalculator.EdgeIds(ShapeKind.UShape).Count);
        Assert.Equal(8, GeometryCalculator.CornerIds(ShapeKind.UShape).Count);
    }

    [Fact]
    public void Calculator_rejects_invalid_dimensions_when_called_directly()
    {
        DesignValidationException negative = Assert.Throws<DesignValidationException>(
            () => _calculator.Calculate(new RectangleDesign(-1m, 12m)));
        Assert.Contains("widthIn must be greater than zero", negative.Message);

        DesignValidationException lShape = Assert.Throws<DesignValidationException>(
            () => _calculator.Calculate(new LShapeDesign(84m, 60m, 60m, 30m)));
        Assert.Contains("legDepthIn must be less than overallDepthIn", lShape.Message);

        DesignValidationException uShape = Assert.Throws<DesignValidationException>(
            () => _calculator.Calculate(new UShapeDesign(96m, 60m, 60m, 24m, 24m)));
        Assert.Contains("backDepthIn must be less than overallDepthIn", uShape.Message);
    }

    [Fact]
    public void Maximum_dimension_is_accepted_and_larger_dimension_is_rejected()
    {
        decimal maximum = DesignRules.MaximumDimensionIn;

        JobGeometry geometry = _calculator.Calculate(new RectangleDesign(maximum, maximum));
        Assert.Equal(maximum * maximum, geometry.AreaSqIn);

        DesignValidationException exception = Assert.Throws<DesignValidationException>(
            () => _calculator.Calculate(new RectangleDesign(maximum + 0.01m, maximum)));

        Assert.Contains($"widthIn must not exceed {maximum} inches", exception.Message);
    }

    [Fact]
    public void Decimal_measurements_are_preserved_without_rounding()
    {
        JobGeometry geometry = _calculator.Calculate(new RectangleDesign(1m, 1m));

        Assert.Equal(1m, geometry.AreaSqIn);
        Assert.Equal(1m / 144m, geometry.AreaSqFt);
        Assert.Equal(4m / 12m, geometry.PerimeterRunningFt);
        Assert.All(geometry.Edges, edge => Assert.Equal(1m / 12m, edge.LengthRunningFt));
        Assert.NotEqual(0.33m, geometry.PerimeterRunningFt);
    }

    private static void AssertVertices(JobGeometry geometry, params PointIn[] expected)
    {
        Assert.Equal(expected, geometry.Corners.Select(corner => corner.Point));

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], geometry.Edges[i].Start);
            Assert.Equal(expected[(i + 1) % expected.Length], geometry.Edges[i].End);
        }
    }
}
