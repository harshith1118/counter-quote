using System.ComponentModel.DataAnnotations;

namespace CounterQuote.Api.Models;

public class Job
{
    public int Id { get; set; }

    [Required]
    public string CustomerName { get; set; } = "";

    public string Material { get; set; } = "";

    public DateTime CreatedDate { get; set; }

    public string? DesignJson { get; set; }

    public string? QuoteJson { get; set; }

    public decimal? TotalPrice { get; set; }

    public string? CurrencyCode { get; set; }
}
