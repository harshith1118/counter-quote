using System.Text.Json;
using CounterQuote.Api.Data;
using CounterQuote.Api.Dtos;
using CounterQuote.Api.Models;
using CounterQuote.Api.Pricing;
using CounterQuote.Api.Pricing.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CounterQuote.Api.Controllers;

[ApiController]
[Route("api/jobs")]
public class JobsController(
    AppDbContext db,
    DesignValidator validator,
    GeometryCalculator geometryCalculator,
    DesignPersistenceMapper mapper,
    QuoteSnapshotFactory quoteFactory,
    QuoteFingerprintService fingerprint,
    RateCardRegistry rateCardRegistry) : ControllerBase
{
    private static readonly string[] AllowedMaterials = ["Granite", "Quartz", "Marble"];

    [HttpGet]
    public async Task<ActionResult<List<JobResponse>>> GetAll()
    {
        List<Job> jobs = await db.Jobs
            .AsNoTracking()
            .OrderByDescending(job => job.Id)
            .ToListAsync();

        var responses = new List<JobResponse>(jobs.Count);
        foreach (Job job in jobs)
        {
            JobResponse? response = MapForGet(job, out ObjectResult? problem);
            if (problem is not null)
                return problem;
            responses.Add(response!);
        }

        return responses;
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<JobResponse>> Get(int id)
    {
        Job? job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id);
        if (job is null)
            return NotFound();

        JobResponse? response = MapForGet(job, out ObjectResult? problem);
        if (problem is not null)
            return problem;
        return response!;
    }

    [HttpPost]
    public async Task<ActionResult<JobResponse>> Create(SaveJobRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TryValidateRequest(request.CustomerName, request.Material, request.RateCardRequest,
                out RateCard? rateCard, out BadRequestObjectResult? validationProblem))
            return validationProblem!;

        var job = new Job
        {
            CustomerName = request.CustomerName,
            Material = request.Material,
            CreatedDate = DateTime.UtcNow,
            TotalPrice = null,
            CurrencyCode = null
        };

        if (!DesignSupplied(request.Design))
        {
            job.QuoteJson = quoteFactory.CreateDraft(job.CreatedDate, rateCard);
        }
        else
        {
            if (!TryValidateDesign(request.Design, out string canonicalDesignJson, out ValidatedDesign design,
                    out JobGeometry jobGeometry, out validationProblem))
                return validationProblem!;

            rateCard ??= rateCardRegistry.DefaultCard;
            QuoteComputationResult quote = quoteFactory.CreateForDesign(
                canonicalDesignJson, design, jobGeometry, job.Material, rateCard, job.CreatedDate);
            job.DesignJson = canonicalDesignJson;
            job.QuoteJson = quote.Json;
            job.TotalPrice = quote.TotalPrice;
            job.CurrencyCode = quote.CurrencyCode;
        }

        db.Jobs.Add(job);
        await db.SaveChangesAsync();

        JobResponse? response = MapForGet(job, out ObjectResult? storedDataProblem);
        if (storedDataProblem is not null)
            return storedDataProblem;
        return CreatedAtAction(nameof(Get), new { id = job.Id }, response);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<JobResponse>> Update(int id, UpdateJobRequest changes)
    {
        ArgumentNullException.ThrowIfNull(changes);

        Job? job = await db.Jobs.FindAsync(id);
        if (job is null)
            return NotFound();

        if (!TryValidateRequest(changes.CustomerName, changes.Material, changes.RateCardRequest,
                out RateCard? suppliedRateCard, out BadRequestObjectResult? validationProblem))
            return validationProblem!;

        _ = MapForGet(job, out ObjectResult? storedStateProblem);
        if (storedStateProblem is not null)
            return storedStateProblem;

        string? nextDesignJson = job.DesignJson;
        string? nextQuoteJson = job.QuoteJson;
        decimal? nextTotalPrice = job.TotalPrice;
        string? nextCurrencyCode = job.CurrencyCode;

        if (DesignSupplied(changes.Design))
        {
            if (!TryValidateDesign(changes.Design, out string canonicalDesignJson, out ValidatedDesign design,
                    out JobGeometry jobGeometry, out validationProblem))
                return validationProblem!;

            if (!TryGetStoredRateCard(job, out RateCard? storedRateCard, out ObjectResult? storedDataProblem))
                return storedDataProblem!;

            RateCard effectiveRateCard = suppliedRateCard ?? storedRateCard ?? rateCardRegistry.DefaultCard;
            QuoteComputationResult quote = quoteFactory.CreateForDesign(
                canonicalDesignJson, design, jobGeometry, changes.Material, effectiveRateCard, DateTime.UtcNow);

            nextDesignJson = canonicalDesignJson;
            nextQuoteJson = quote.Json;
            nextTotalPrice = quote.TotalPrice;
            nextCurrencyCode = quote.CurrencyCode;
        }
        else if (job.DesignJson is null)
        {
            if (suppliedRateCard is not null)
            {
                nextQuoteJson = quoteFactory.CreateDraft(DateTime.UtcNow, suppliedRateCard);
            }
            else
            {
                nextQuoteJson = job.QuoteJson ?? quoteFactory.CreateDraft(DateTime.UtcNow);
            }
            nextTotalPrice = null;
            nextCurrencyCode = null;
        }
        else
        {
            bool materialChanged = !string.Equals(job.Material, changes.Material, StringComparison.Ordinal);
            bool rateCardChanged = false;

            if (suppliedRateCard is not null)
            {
                if (!TryGetStoredRateCard(job, out RateCard? storedRateCard, out ObjectResult? storedDataProblem))
                    return storedDataProblem!;

                rateCardChanged = storedRateCard is null ||
                                  !string.Equals(suppliedRateCard.RateCardId, storedRateCard.RateCardId, StringComparison.Ordinal) ||
                                  !string.Equals(suppliedRateCard.RateCardVersion, storedRateCard.RateCardVersion, StringComparison.Ordinal);
            }

            if (materialChanged || rateCardChanged)
            {
                if (!TryGetStoredRateCard(job, out RateCard? storedRateCard, out ObjectResult? storedDataProblem))
                    return storedDataProblem!;

                RateCard effectiveRateCard = suppliedRateCard ?? storedRateCard ?? rateCardRegistry.DefaultCard;
                if (!TryRegenerateQuoteFromStoredDesign(job, changes.Material, effectiveRateCard,
                        out QuoteComputationResult? regenerated, out storedDataProblem))
                    return storedDataProblem!;

                nextDesignJson = job.DesignJson;
                nextQuoteJson = regenerated!.Json;
                nextTotalPrice = regenerated.TotalPrice;
                nextCurrencyCode = regenerated.CurrencyCode;
            }
        }

        job.CustomerName = changes.CustomerName;
        job.Material = changes.Material;
        job.DesignJson = nextDesignJson;
        job.QuoteJson = nextQuoteJson;
        job.TotalPrice = nextTotalPrice;
        job.CurrencyCode = nextCurrencyCode;

        await db.SaveChangesAsync();

        JobResponse? response = MapForGet(job, out ObjectResult? responseProblem);
        if (responseProblem is not null)
            return responseProblem;
        return response!;
    }

    private bool TryValidateDesign(
        JsonElement design,
        out string canonicalDesignJson,
        out ValidatedDesign validatedDesign,
        out JobGeometry jobGeometry,
        out BadRequestObjectResult? problem)
    {
        canonicalDesignJson = "";
        validatedDesign = null!;
        jobGeometry = null!;
        problem = null;

        if (design.ValueKind != JsonValueKind.Object)
        {
            problem = RequestProblem(new Dictionary<string, string[]>
            {
                ["design"] = ["Design must be a JSON object."]
            });
            return false;
        }

        try
        {
            validatedDesign = validator.ValidateJson(design.GetRawText());
            canonicalDesignJson = mapper.Serialize(validatedDesign);
            jobGeometry = geometryCalculator.Calculate(validatedDesign.ShapeData);
            return true;
        }
        catch (DesignValidationException exception)
        {
            problem = RequestProblem(new Dictionary<string, string[]>
            {
                ["design"] = exception.Errors.ToArray()
            });
            return false;
        }
    }

    private bool TryRegenerateQuoteFromStoredDesign(
        Job job,
        string material,
        RateCard rateCard,
        out QuoteComputationResult? quote,
        out ObjectResult? problem)
    {
        quote = null;
        problem = null;

        if (!mapper.TryReadCanonicalDesign(job.DesignJson!, out ValidatedDesign design, out string? designError))
        {
            problem = StoredDataProblem(designError ?? "Stored design JSON is invalid.");
            return false;
        }

        try
        {
            JobGeometry jobGeometry = geometryCalculator.Calculate(design.ShapeData);
            quote = quoteFactory.CreateForDesign(job.DesignJson!, design, jobGeometry, material, rateCard, DateTime.UtcNow);
            return true;
        }
        catch (DesignValidationException exception)
        {
            problem = StoredDataProblem($"Stored design JSON is invalid: {exception.Message}");
            return false;
        }
    }

    private bool TryGetStoredRateCard(Job job, out RateCard? rateCard, out ObjectResult? problem)
    {
        rateCard = null;
        problem = null;

        if (job.QuoteJson is null)
            return true;

        if (!quoteFactory.TryReadMetadata(job.QuoteJson, out QuoteMetadata metadata, out string? error))
        {
            problem = StoredDataProblem(error ?? "Stored quote JSON is invalid.");
            return false;
        }

        if (metadata.RateCardId is not null && metadata.RateCardVersion is not null)
        {
            if (rateCardRegistry.TryGet(metadata.RateCardId, metadata.RateCardVersion, out RateCard? found))
            {
                rateCard = found;
            }
            // Legacy/unknown stored rate card is not resolved here; regeneration will use default if needed.
        }

        return true;
    }

    private JobResponse? MapForGet(Job job, out ObjectResult? problem)
    {
        problem = null;
        JobResponse response = BaseResponse(job);

        if (!AllowedMaterials.Contains(job.Material, StringComparer.Ordinal))
        {
            problem = StoredDataProblem("Stored material is invalid.");
            return null;
        }

        if (job.DesignJson is null)
        {
            response.Design = null;

            if (job.QuoteJson is null)
            {
                SetDraftValidation(response);
                return response;
            }

            if (!quoteFactory.TryReadMetadata(job.QuoteJson, out QuoteMetadata metadata, out string? error) ||
                metadata.Status != "draft" ||
                metadata.Fingerprint is not null)
            {
                problem = StoredDataProblem(error ?? "Stored draft quote is inconsistent.");
                return null;
            }

            if (!TryParseStoredJson(job.QuoteJson, out JsonElement quoteJson, out problem))
                return null;

            response.Quote = quoteJson;
            SetDraftValidation(response, metadata.Reasons);
            return response;
        }

        if (string.IsNullOrWhiteSpace(job.QuoteJson))
        {
            problem = StoredDataProblem("Stored quote JSON is missing.");
            return null;
        }

        if (!mapper.TryReadCanonicalDesign(job.DesignJson, out _, out string? designError))
        {
            problem = StoredDataProblem(designError ?? "Stored design JSON is invalid.");
            return null;
        }

        if (!quoteFactory.TryReadMetadata(job.QuoteJson, out QuoteMetadata quoteMetadata, out string? quoteError))
        {
            problem = StoredDataProblem(quoteError ?? "Stored quote JSON is invalid.");
            return null;
        }

        if (quoteMetadata.Status is not ("incomplete" or "complete") || quoteMetadata.Fingerprint is null)
        {
            problem = StoredDataProblem("Stored quote does not match the stored design.");
            return null;
        }

        if (!TryParseStoredJson(job.DesignJson, out JsonElement designJson, out problem) ||
            !TryParseStoredJson(job.QuoteJson, out JsonElement storedQuoteJson, out problem))
            return null;

        string expectedFingerprint = fingerprint.Compute(
            job.DesignJson,
            job.Material,
            quoteMetadata.RateCardId,
            quoteMetadata.RateCardVersion);

        bool matches = string.Equals(expectedFingerprint, quoteMetadata.Fingerprint, StringComparison.Ordinal);
        bool? rateCardAvailable = null;
        if (quoteMetadata.RateCardId is not null && quoteMetadata.RateCardVersion is not null)
            rateCardAvailable = rateCardRegistry.TryGet(quoteMetadata.RateCardId, quoteMetadata.RateCardVersion, out _);

        response.Design = designJson;
        response.Quote = storedQuoteJson;
        response.TotalPrice = ReadTotalPrice(storedQuoteJson);
        response.CurrencyCode = ReadCurrencyCode(storedQuoteJson);
        response.QuoteValidation = new QuoteValidationResponse
        {
            StoredStatus = quoteMetadata.Status,
            ReportedStatus = matches ? quoteMetadata.Status : "staleQuote",
            FingerprintMatches = matches,
            RateCardAvailable = rateCardAvailable,
            Reasons = quoteMetadata.Reasons
        };

        return response;
    }

    private static decimal? ReadTotalPrice(JsonElement quoteJson)
    {
        if (!quoteJson.TryGetProperty("pricing", out JsonElement pricing) || pricing.ValueKind != JsonValueKind.Object)
            return null;
        if (!pricing.TryGetProperty("total", out JsonElement total))
            return null;
        return total.ValueKind == JsonValueKind.Number && total.TryGetDecimal(out decimal value) ? value : null;
    }

    private static string? ReadCurrencyCode(JsonElement quoteJson)
    {
        if (!quoteJson.TryGetProperty("pricing", out JsonElement pricing) || pricing.ValueKind != JsonValueKind.Object)
            return null;
        if (!pricing.TryGetProperty("currencyCode", out JsonElement currency))
            return null;
        return currency.ValueKind == JsonValueKind.String ? currency.GetString() : null;
    }

    private static JobResponse BaseResponse(Job job) => new()
    {
        Id = job.Id,
        CustomerName = job.CustomerName,
        Material = job.Material,
        CreatedDate = job.CreatedDate,
        TotalPrice = job.TotalPrice,
        CurrencyCode = job.CurrencyCode,
        IndicativeMarketRange = null
    };

    private static void SetDraftValidation(JobResponse response, IReadOnlyList<string>? reasons = null)
    {
        response.QuoteValidation = new QuoteValidationResponse
        {
            StoredStatus = "draft",
            ReportedStatus = "draft",
            FingerprintMatches = null,
            RateCardAvailable = null,
            Reasons = reasons ?? []
        };
    }

    private static bool TryParseStoredJson(string json, out JsonElement element, out ObjectResult? problem)
    {
        element = default;
        problem = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            element = document.RootElement.Clone();
            return true;
        }
        catch (JsonException exception)
        {
            problem = StoredDataProblem($"Stored JSON is invalid: {exception.Message}");
            return false;
        }
    }

    private static bool DesignSupplied(JsonElement design) =>
        design.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    private bool TryValidateRequest(
        string customerName,
        string material,
        RateCardRequest? request,
        out RateCard? rateCard,
        out BadRequestObjectResult? problem)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(customerName))
            errors["customerName"] = ["Customer name is required."];

        if (!AllowedMaterials.Contains(material, StringComparer.Ordinal))
            errors["material"] = ["Material must be Granite, Quartz, or Marble."];

        rateCard = null;
        if (!TryParseRateCard(request, out string? rateCardId, out string? rateCardVersion, out string? rateCardError))
        {
            errors["rateCardRequest"] = [rateCardError!];
        }
        else if (rateCardId is not null && rateCardVersion is not null)
        {
            if (!rateCardRegistry.TryGet(rateCardId, rateCardVersion, out RateCard? found))
            {
                errors["rateCardRequest"] =
                    [$"Rate card '{rateCardId}' version '{rateCardVersion}' was not found or is not available."];
            }
            else
            {
                rateCard = found;
            }
        }

        if (errors.Count > 0)
        {
            problem = RequestProblem(errors);
            return false;
        }

        problem = null;
        return true;
    }

    private static bool TryParseRateCard(
        RateCardRequest? request,
        out string? rateCardId,
        out string? rateCardVersion,
        out string? error)
    {
        rateCardId = null;
        rateCardVersion = null;
        error = null;

        if (request is null)
            return true;

        bool hasId = !string.IsNullOrWhiteSpace(request.RateCardId);
        bool hasVersion = !string.IsNullOrWhiteSpace(request.RateCardVersion);

        if (!hasId && !hasVersion)
            return true;

        if (hasId && hasVersion)
        {
            rateCardId = request.RateCardId!.Trim();
            rateCardVersion = request.RateCardVersion!.Trim();
            return true;
        }

        error = "rateCardId and rateCardVersion must be supplied together.";
        return false;
    }

    private static BadRequestObjectResult RequestProblem(Dictionary<string, string[]> errors) =>
        new(new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Invalid request"
        });

    private static ObjectResult StoredDataProblem(string message) =>
        new(new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["storedData"] = [message]
        })
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Stored data is invalid"
        })
        {
            StatusCode = StatusCodes.Status500InternalServerError
        };
}
