using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CounterQuote.Api.Pricing;

/// <summary>
/// Computes the approved SHA-256 fingerprint over canonical design, material,
/// rate-card ID, and rate-card version. Missing rate-card values are explicit nulls.
/// </summary>
public sealed class QuoteFingerprintService
{
    public string Compute(
        string canonicalDesignJson,
        string material,
        string? rateCardId,
        string? rateCardVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalDesignJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(material);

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
            writer.WritePropertyName("design");
            writer.WriteRawValue(canonicalDesignJson, skipInputValidation: false);
            writer.WriteString("material", material);

            if (rateCardId is null)
                writer.WriteNull("rateCardId");
            else
                writer.WriteString("rateCardId", rateCardId);

            if (rateCardVersion is null)
                writer.WriteNull("rateCardVersion");
            else
                writer.WriteString("rateCardVersion", rateCardVersion);

            writer.WriteEndObject();
        }

        byte[] hash = SHA256.HashData(buffer.ToArray());
        return $"sha256:{Convert.ToHexString(hash).ToLowerInvariant()}";
    }
}
