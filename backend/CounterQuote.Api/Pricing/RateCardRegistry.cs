namespace CounterQuote.Api.Pricing;

public sealed class RateCardRegistry
{
    public const string DemoRateCardId = "bengaluru-demo";
    public const string DemoRateCardVersion = "1";

    private readonly IReadOnlyDictionary<(string Id, string Version), RateCard> _cards;
    private readonly RateCard _defaultCard;

    public RateCardRegistry()
    {
        RateCard demo = BuildDemoCard();
        string expectedHash = RateCardContentHasher.Compute(demo with { ContentHash = "" });
        demo = demo with { ContentHash = expectedHash };

        var cards = new Dictionary<(string, string), RateCard>
        {
            [(demo.RateCardId, demo.RateCardVersion)] = demo
        };

        _cards = cards;
        _defaultCard = demo;
        ValidateIntegrity();
    }

    public RateCard DefaultCard => _defaultCard;

    public IReadOnlyCollection<RateCard> All => _cards.Values.ToArray();

    public bool TryGet(string rateCardId, string rateCardVersion, out RateCard? card)
    {
        if (_cards.TryGetValue((rateCardId, rateCardVersion), out RateCard? found))
        {
            card = found;
            return true;
        }

        card = null;
        return false;
    }

    public RateCard Resolve(string? rateCardId, string? rateCardVersion)
    {
        if (rateCardId is null && rateCardVersion is null)
            return _defaultCard;

        if (rateCardId is null || rateCardVersion is null)
            throw new ArgumentException("Rate-card ID and version must be supplied together.");

        if (TryGet(rateCardId, rateCardVersion, out RateCard? card))
            return card!;

        throw new RateCardNotFoundException(rateCardId, rateCardVersion);
    }

    private void ValidateIntegrity()
    {
        var seen = new HashSet<(string, string)>();
        foreach (RateCard card in _cards.Values)
        {
            if (!seen.Add((card.RateCardId, card.RateCardVersion)))
                throw new InvalidOperationException(
                    $"Duplicate rate-card version '{card.RateCardId}:{card.RateCardVersion}'.");

            string actual = RateCardContentHasher.Compute(card with { ContentHash = "" });
            if (!string.Equals(actual, card.ContentHash, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"Rate-card content hash mismatch for '{card.RateCardId}:{card.RateCardVersion}'.");
        }
    }

    private static RateCard BuildDemoCard() => new(
        RateCardId: DemoRateCardId,
        RateCardVersion: DemoRateCardVersion,
        CurrencyCode: "INR",
        Market: "Bengaluru, Karnataka, India",
        PricingBasis: "Separate material and fabrication/installation charges",
        Status: RateCardStatus.Demo,
        GstConfigured: false,
        MaterialRatesPerSqFt: new Dictionary<string, decimal>(StringComparer.Ordinal)
        {
            ["Granite"] = 300m,
            ["Quartz"] = 750m,
            ["Marble"] = 500m
        },
        FabricationInstallationPerSqFt: 70m,
        EdgeProfileRatesPerRunningFt: new Dictionary<string, decimal>(StringComparer.Ordinal)
        {
            ["eased"] = 75m,
            ["bullnose"] = 125m
        },
        SinkCutoutRateEach: 1000m,
        CornerTreatmentRatesEach: new Dictionary<string, decimal>(StringComparer.Ordinal)
        {
            ["square"] = 0m,
            ["rounded"] = 100m
        },
        ContentHash: "");
}

public sealed class RateCardNotFoundException : Exception
{
    public RateCardNotFoundException(string rateCardId, string rateCardVersion)
        : base($"Rate card '{rateCardId}' version '{rateCardVersion}' was not found.")
    {
        RateCardId = rateCardId;
        RateCardVersion = rateCardVersion;
    }

    public string RateCardId { get; }
    public string RateCardVersion { get; }
}
