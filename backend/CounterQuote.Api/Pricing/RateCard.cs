using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CounterQuote.Api.Pricing;

public enum RateCardStatus
{
    Demo,
    Approved
}

public sealed record RateCard(
    string RateCardId,
    string RateCardVersion,
    string CurrencyCode,
    string Market,
    string PricingBasis,
    RateCardStatus Status,
    bool GstConfigured,
    IReadOnlyDictionary<string, decimal> MaterialRatesPerSqFt,
    decimal FabricationInstallationPerSqFt,
    IReadOnlyDictionary<string, decimal> EdgeProfileRatesPerRunningFt,
    decimal SinkCutoutRateEach,
    IReadOnlyDictionary<string, decimal> CornerTreatmentRatesEach,
    string ContentHash)
{
    public bool IsDemo => Status == RateCardStatus.Demo;
}

public static class RateCardContentHasher
{
    public static string Compute(RateCard card)
    {
        ArgumentNullException.ThrowIfNull(card);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(
                   buffer,
                   new JsonWriterOptions
                   {
                       Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                       Indented = false
                   }))
        {
            writer.WriteStartObject();
            writer.WriteString("rateCardId", card.RateCardId);
            writer.WriteString("rateCardVersion", card.RateCardVersion);
            writer.WriteString("currencyCode", card.CurrencyCode);
            writer.WriteString("market", card.Market);
            writer.WriteString("pricingBasis", card.PricingBasis);
            writer.WriteString("status", card.Status.ToString());
            writer.WriteBoolean("gstConfigured", card.GstConfigured);

            writer.WritePropertyName("materialRatesPerSqFt");
            writer.WriteStartObject();
            foreach (var pair in card.MaterialRatesPerSqFt.OrderBy(p => p.Key, StringComparer.Ordinal))
                CanonicalJson.WriteDecimal(writer, pair.Key, pair.Value);
            writer.WriteEndObject();

            CanonicalJson.WriteDecimal(writer, "fabricationInstallationPerSqFt", card.FabricationInstallationPerSqFt);

            writer.WritePropertyName("edgeProfileRatesPerRunningFt");
            writer.WriteStartObject();
            foreach (var pair in card.EdgeProfileRatesPerRunningFt.OrderBy(p => p.Key, StringComparer.Ordinal))
                CanonicalJson.WriteDecimal(writer, pair.Key, pair.Value);
            writer.WriteEndObject();

            CanonicalJson.WriteDecimal(writer, "sinkCutoutRateEach", card.SinkCutoutRateEach);

            writer.WritePropertyName("cornerTreatmentRatesEach");
            writer.WriteStartObject();
            foreach (var pair in card.CornerTreatmentRatesEach.OrderBy(p => p.Key, StringComparer.Ordinal))
                CanonicalJson.WriteDecimal(writer, pair.Key, pair.Value);
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        byte[] hash = SHA256.HashData(buffer.ToArray());
        return $"sha256:{Convert.ToHexString(hash).ToLowerInvariant()}";
    }
}
