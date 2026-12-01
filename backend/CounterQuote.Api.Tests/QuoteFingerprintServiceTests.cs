using CounterQuote.Api.Pricing;

namespace CounterQuote.Api.Tests;

public class QuoteFingerprintServiceTests
{
    private readonly QuoteFingerprintService _service = new();
    private readonly DesignValidator _validator = new();
    private readonly DesignPersistenceMapper _mapper = new(new DesignValidator());

    [Fact]
    public void Fixed_vector_matches_expected_hash()
    {
        string fingerprint = _service.Compute(
            TestFixtures.FixedVectorDesignJson,
            "Granite",
            null,
            null);

        Assert.Equal(TestFixtures.FixedVectorFingerprint, fingerprint);
    }

    [Fact]
    public void Changing_material_changes_fingerprint()
    {
        string granite = _service.Compute(TestFixtures.FixedVectorDesignJson, "Granite", null, null);
        string marble = _service.Compute(TestFixtures.FixedVectorDesignJson, "Marble", null, null);

        Assert.NotEqual(granite, marble);
    }

    [Fact]
    public void Changing_rate_card_id_or_version_changes_fingerprint()
    {
        string none = _service.Compute(TestFixtures.FixedVectorDesignJson, "Granite", null, null);
        string v1 = _service.Compute(TestFixtures.FixedVectorDesignJson, "Granite", "bengaluru-granite-2026", "v1");
        string v2 = _service.Compute(TestFixtures.FixedVectorDesignJson, "Granite", "bengaluru-granite-2026", "v2");
        string otherId = _service.Compute(TestFixtures.FixedVectorDesignJson, "Granite", "other-card", "v1");

        Assert.NotEqual(none, v1);
        Assert.NotEqual(v1, v2);
        Assert.NotEqual(v1, otherId);
    }

    [Fact]
    public void Equivalent_decimal_representations_produce_same_fingerprint()
    {
        string integerDesign = Canonical(TestFixtures.SimpleRectangle("84"));
        string trailingZerosDesign = Canonical(TestFixtures.SimpleRectangle("84.000000"));

        string integer = _service.Compute(integerDesign, "Granite", null, null);
        string trailingZeros = _service.Compute(trailingZerosDesign, "Granite", null, null);

        Assert.Equal(integer, trailingZeros);
    }

    private string Canonical(string designJson) =>
        _mapper.Serialize(_validator.ValidateJson(designJson));
}
