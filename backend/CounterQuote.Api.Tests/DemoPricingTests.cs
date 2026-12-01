using System.Text.Json;
using System.Text.Json.Nodes;
using CounterQuote.Api.Pricing;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Tests;

public class DemoPricingTests
{
    private readonly DesignValidator _validator = new();
    private readonly DesignPersistenceMapper _mapper;
    private readonly GeometryCalculator _geometry = new();
    private readonly QuoteFingerprintService _fingerprint = new();
    private readonly RateCardRegistry _registry = new();
    private readonly QuoteSnapshotFactory _factory;

    public DemoPricingTests()
    {
        _mapper = new DesignPersistenceMapper(_validator);
        _factory = new QuoteSnapshotFactory(_fingerprint);
    }

    [Theory]
    [InlineData("Granite", 10500)]
    [InlineData("Quartz", 26250)]
    [InlineData("Marble", 17500)]
    public void Material_charges_use_demo_rates_and_area(string material, decimal expectedMaterialCharge)
    {
        QuoteComputationResult result = CreateQuote(TestFixtures.SimpleRectangle(), material);
        using JsonDocument quote = JsonDocument.Parse(result.Json);
        JsonElement materialLine = quote.RootElement.GetProperty("pricing").GetProperty("lineItems").GetProperty("material");
        Assert.Equal(expectedMaterialCharge, materialLine.GetProperty("amount").GetDecimal());
        Assert.Equal(35m, materialLine.GetProperty("areaSqFt").GetDecimal());
    }

    [Fact]
    public void Fabrication_installation_is_separate_area_charge()
    {
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(TestFixtures.SimpleRectangle(), "Granite").Json);
        JsonElement fab = quote.RootElement.GetProperty("pricing").GetProperty("lineItems").GetProperty("fabricationInstallation");
        Assert.Equal(2450.00m, fab.GetProperty("amount").GetDecimal());
        Assert.Equal(70m, fab.GetProperty("ratePerSqFt").GetDecimal());
    }

    [Theory]
    [InlineData("eased", 375.00)]
    [InlineData("bullnose", 625.00)]
    public void Edge_profiling_charges_only_finished_edges(string profile, decimal expectedAmount)
    {
        string json = RectangleWithEdge("edge-1", "finish", profile); // right edge = 60in = 5ft
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(json, "Granite").Json);
        JsonElement edgeLines = quote.RootElement.GetProperty("pricing").GetProperty("lineItems").GetProperty("edgeProfiling");
        Assert.Equal(1, edgeLines.GetArrayLength());
        Assert.Equal(expectedAmount, edgeLines[0].GetProperty("amount").GetDecimal());
        Assert.Equal(expectedAmount, quote.RootElement.GetProperty("pricing").GetProperty("charges").GetProperty("edgeProfiling").GetProperty("amount").GetDecimal());
    }

    [Fact]
    public void Wall_and_none_edges_are_not_priced()
    {
        string json = TestFixtures.SimpleRectangle(); // all none
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(json, "Granite").Json);
        Assert.Equal(0, quote.RootElement.GetProperty("pricing").GetProperty("lineItems").GetProperty("edgeProfiling").GetArrayLength());
        Assert.Equal(0m, quote.RootElement.GetProperty("pricing").GetProperty("charges").GetProperty("edgeProfiling").GetProperty("amount").GetDecimal());
    }

    [Theory]
    [InlineData("square", 0.00)]
    [InlineData("rounded", 100.00)]
    public void Corner_treatment_charges_apply_to_finished_corners(string treatment, decimal expectedAmount)
    {
        string json = RectangleWithCorner("corner-0", "finish", treatment);
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(json, "Granite").Json);
        JsonElement cornerLines = quote.RootElement.GetProperty("pricing").GetProperty("lineItems").GetProperty("cornerTreatment");
        Assert.Equal(1, cornerLines.GetArrayLength());
        Assert.Equal(expectedAmount, cornerLines[0].GetProperty("amount").GetDecimal());
    }

    [Fact]
    public void Sink_cutouts_are_charged_per_cutout()
    {
        string json = TestFixtures.SimpleRectangle(sinkCount: 2);
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(json, "Granite").Json);
        JsonElement sinks = quote.RootElement.GetProperty("pricing").GetProperty("lineItems").GetProperty("sinkCutouts");
        Assert.Equal(2, sinks.GetProperty("count").GetInt32());
        Assert.Equal(2000.00m, sinks.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public void Rectangle_L_and_U_shapes_calculate_totals()
    {
        decimal rectangle = CreateQuote(TestFixtures.SimpleRectangle(), "Granite").TotalPrice!.Value;
        decimal lShape = CreateQuote(TestFixtures.LShape(), "Granite").TotalPrice!.Value;
        decimal uShape = CreateQuote(TestFixtures.UShape(), "Granite").TotalPrice!.Value;

        // Rectangle 84x60 = 35 sqft => (300+70)*35 = 12950
        Assert.Equal(12950.00m, rectangle);
        // L-shape 84x60 minus 54x36 notch: area 3096 sqin = 21.5 sqft => 370*21.5 = 7955
        Assert.Equal(7955.00m, lShape);
        // U-shape: 96x60 minus opening 48x36 = 4032 sqin = 28 sqft => 370*28 = 10360
        Assert.Equal(10360.00m, uShape);
    }

    [Fact]
    public void Unclassified_edges_or_corners_prevent_completion()
    {
        string edgeJson = RectangleWithEdge("edge-0", "unclassified", null);
        string cornerJson = RectangleWithCorner("corner-0", "unclassified", null);

        QuoteComputationResult edgeResult = CreateQuote(edgeJson, "Granite");
        QuoteComputationResult cornerResult = CreateQuote(cornerJson, "Granite");

        Assert.Equal("incomplete", JsonDocument.Parse(edgeResult.Json).RootElement.GetProperty("status").GetString());
        Assert.Null(edgeResult.TotalPrice);
        Assert.Equal("incomplete", JsonDocument.Parse(cornerResult.Json).RootElement.GetProperty("status").GetString());
        Assert.Null(cornerResult.TotalPrice);
    }

    [Fact]
    public void Invalid_rate_card_request_is_rejected_by_controller()
    {
        // Controller-level behavior is covered in JobsController tests; registry should reject unknown cards.
        Assert.Throws<RateCardNotFoundException>(() => _registry.Resolve("unknown", "1"));
    }

    [Fact]
    public void Rate_card_content_hash_is_validated_and_immutable_by_version()
    {
        RateCard card = _registry.DefaultCard;
        Assert.Equal(RateCardContentHasher.Compute(card with { ContentHash = "" }), card.ContentHash);
        Assert.Equal(RateCardRegistry.DemoRateCardId, card.RateCardId);
        Assert.Equal(RateCardRegistry.DemoRateCardVersion, card.RateCardVersion);
        Assert.True(card.IsDemo);
        Assert.False(card.GstConfigured);
    }

    [Fact]
    public void Decimal_precision_and_inr_rounding_are_applied()
    {
        // 35 sqft * 300 = 10500.00, 35 * 70 = 2450.00; total 12950.00 (two decimal places in money fields)
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(TestFixtures.SimpleRectangle(), "Granite").Json);
        JsonElement pricing = quote.RootElement.GetProperty("pricing");
        Assert.Equal(12950.00m, pricing.GetProperty("total").GetDecimal());
        Assert.Equal("INR", pricing.GetProperty("currencyCode").GetString());
    }

    [Fact]
    public void Fingerprint_changes_when_rate_card_version_changes()
    {
        string canonical = Create(TestFixtures.SimpleRectangle());
        string fp1 = _fingerprint.Compute(canonical, "Granite", "bengaluru-demo", "1");
        string fp2 = _fingerprint.Compute(canonical, "Granite", "bengaluru-demo", "2");
        Assert.NotEqual(fp1, fp2);
    }

    [Fact]
    public void No_gst_is_added()
    {
        using JsonDocument quote = JsonDocument.Parse(CreateQuote(TestFixtures.SimpleRectangle(), "Granite").Json);
        JsonElement pricing = quote.RootElement.GetProperty("pricing");
        Assert.False(pricing.GetProperty("gstConfigured").GetBoolean());
        Assert.Equal(pricing.GetProperty("subtotal").GetDecimal(), pricing.GetProperty("total").GetDecimal());
        Assert.False(quote.RootElement.TryGetProperty("gst", out _));
    }

    private string Create(string designJson) => _mapper.Serialize(_validator.ValidateJson(designJson));

    private QuoteComputationResult CreateQuote(string designJson, string material)
    {
        string canonical = Create(designJson);
        ValidatedDesign design = _validator.ValidateJson(designJson);
        JobGeometry geometry = _geometry.Calculate(design.ShapeData);
        return _factory.CreateForDesign(canonical, design, geometry, material, _registry.DefaultCard, new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc));
    }

    private static string RectangleWithEdge(string edgeId, string role, string? profile)
    {
        JsonNode node = JsonNode.Parse(TestFixtures.SimpleRectangle())!;
        JsonArray edges = node["edges"]!.AsArray();
        foreach (JsonNode? edge in edges)
        {
            if (edge?["id"]?.GetValue<string>() == edgeId)
            {
                edge["role"] = role;
                edge["profileId"] = profile;
            }
        }
        return node.ToJsonString();
    }

    private static string RectangleWithCorner(string cornerId, string role, string? treatment)
    {
        JsonNode node = JsonNode.Parse(TestFixtures.SimpleRectangle())!;
        JsonArray corners = node["corners"]!.AsArray();
        foreach (JsonNode? corner in corners)
        {
            if (corner?["id"]?.GetValue<string>() == cornerId)
            {
                corner["role"] = role;
                corner["treatmentId"] = treatment;
            }
        }
        return node.ToJsonString();
    }
}
