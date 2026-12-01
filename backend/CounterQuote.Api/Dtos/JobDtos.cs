using System.Text.Json;

namespace CounterQuote.Api.Dtos;

public sealed class SaveJobRequest
{
    public string CustomerName { get; set; } = "";

    public string Material { get; set; } = "";

    // Undefined = omitted, Null = explicit JSON null, Object = supplied design.
    public JsonElement Design { get; set; }

    public RateCardRequest? RateCardRequest { get; set; }
}

public sealed class UpdateJobRequest
{
    // Accepted for compatibility with the existing frontend payload; ignored.
    public int Id { get; set; }

    public string CustomerName { get; set; } = "";

    public string Material { get; set; } = "";

    // Accepted for compatibility with the existing frontend payload; ignored.
    public DateTime CreatedDate { get; set; }

    // Undefined or Null preserves the stored design and quote.
    public JsonElement Design { get; set; }

    public RateCardRequest? RateCardRequest { get; set; }
}

public sealed class RateCardRequest
{
    public string? RateCardId { get; set; }

    public string? RateCardVersion { get; set; }
}

public sealed class JobResponse
{
    public int Id { get; set; }

    public string CustomerName { get; set; } = "";

    public string Material { get; set; } = "";

    public DateTime CreatedDate { get; set; }

    public JsonElement? Design { get; set; }

    public JsonElement? Quote { get; set; }

    public decimal? TotalPrice { get; set; }

    public string? CurrencyCode { get; set; }

    public QuoteValidationResponse QuoteValidation { get; set; } = new();

    // Reserved in Phase 2; always null.
    public JsonElement? IndicativeMarketRange { get; set; }
}

public sealed class QuoteValidationResponse
{
    public string StoredStatus { get; set; } = "draft";

    public string ReportedStatus { get; set; } = "draft";

    public bool? FingerprintMatches { get; set; }

    public bool? RateCardAvailable { get; set; }

    public IReadOnlyList<string> Reasons { get; set; } = [];
}
