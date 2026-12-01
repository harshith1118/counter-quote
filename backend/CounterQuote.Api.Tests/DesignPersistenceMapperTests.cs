using System.Text.Json;
using CounterQuote.Api.Pricing;

namespace CounterQuote.Api.Tests;

public class DesignPersistenceMapperTests
{
    private readonly DesignValidator _validator = new();
    private readonly DesignPersistenceMapper _mapper;

    public DesignPersistenceMapperTests() => _mapper = new DesignPersistenceMapper(_validator);

    [Fact]
    public void L_shape_dimension_names_and_order_match_phase_one_model()
    {
        string canonical = Serialize(TestFixtures.LShape());

        Assert.Equal(TestFixtures.LShape(), canonical);
        Assert.Equal(
            ["overallWidthIn", "overallDepthIn", "legDepthIn", "legWidthIn"],
            DimensionNames(canonical));
        Assert.DoesNotContain("notchWidthIn", canonical, StringComparison.Ordinal);
        Assert.DoesNotContain("notchDepthIn", canonical, StringComparison.Ordinal);
    }

    [Fact]
    public void U_shape_dimension_names_and_order_match_phase_one_model()
    {
        string canonical = Serialize(TestFixtures.UShape());

        Assert.Equal(TestFixtures.UShape(), canonical);
        Assert.Equal(
            ["overallWidthIn", "overallDepthIn", "backDepthIn", "leftLegWidthIn", "rightLegWidthIn"],
            DimensionNames(canonical));
        Assert.DoesNotContain("openingWidthIn", canonical, StringComparison.Ordinal);
        Assert.DoesNotContain("openingDepthIn", canonical, StringComparison.Ordinal);
    }

    [Fact]
    public void Canonical_design_contains_no_derived_geometry_or_pricing()
    {
        string canonical = Serialize(TestFixtures.FixedVectorDesignJson);

        Assert.DoesNotContain("area", canonical, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("perimeter", canonical, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lengthIn", canonical, StringComparison.Ordinal);
        Assert.DoesNotContain("classification", canonical, StringComparison.Ordinal);
        Assert.DoesNotContain("price", canonical, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rate", canonical, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Canonical_design_round_trips_for_get_and_regeneration()
    {
        string canonical = Serialize(TestFixtures.FixedVectorDesignJson);

        Assert.True(_mapper.TryReadCanonicalDesign(canonical, out _, out string? error));
        Assert.Null(error);
        Assert.False(_mapper.TryReadCanonicalDesign(canonical.Replace("84", "84.0", StringComparison.Ordinal), out _, out _));
    }

    private string Serialize(string json) => _mapper.Serialize(_validator.ValidateJson(json));

    private static string[] DimensionNames(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement
            .GetProperty("dimensions")
            .EnumerateObject()
            .Select(property => property.Name)
            .ToArray();
    }
}
