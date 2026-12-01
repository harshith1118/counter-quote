using System.Text.Json;
using System.Text.Json.Nodes;
using CounterQuote.Api.Controllers;
using CounterQuote.Api.Data;
using CounterQuote.Api.Dtos;
using CounterQuote.Api.Models;
using CounterQuote.Api.Pricing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CounterQuote.Api.Tests;

public class JobsControllerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public JobsControllerTests()
    {
        _connection.Open();
        using AppDbContext db = CreateDb();
        db.Database.Migrate();
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private JobsController CreateController(AppDbContext db) => new(
        db,
        new DesignValidator(),
        new GeometryCalculator(),
        new DesignPersistenceMapper(new DesignValidator()),
        new QuoteSnapshotFactory(new QuoteFingerprintService()),
        new QuoteFingerprintService(),
        new RateCardRegistry());

    private async Task<(int Id, string QuoteJson)> CreateDesignedJobAsync(AppDbContext db)
    {
        JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
        {
            CustomerName = "Rivera",
            Material = "Granite",
            Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
        }));

        return (created.Id, db.Jobs.Single(job => job.Id == created.Id).QuoteJson!);
    }

    [Fact]
    public async Task Created_job_can_be_read_back()
    {
        using (AppDbContext db = CreateDb())
            await CreateController(db).Create(new SaveJobRequest { CustomerName = "Rivera", Material = "Quartz" });

        using AppDbContext readDb = CreateDb();
        JobResponse job = OkValue(await CreateController(readDb).GetAll()).Single();
        Assert.Equal("Rivera", job.CustomerName);
        Assert.Equal("Quartz", job.Material);
        Assert.Null(job.Design);
        Assert.NotNull(job.Quote);
        Assert.Equal("draft", job.Quote!.Value.GetProperty("status").GetString());
        Assert.Null(job.TotalPrice);
        Assert.Null(job.CurrencyCode);
    }

    [Fact]
    public async Task GetAll_returns_multiple_jobs_in_descending_id_order()
    {
        using (AppDbContext db = CreateDb())
        {
            db.Jobs.AddRange(
                new Job { CustomerName = "First", Material = "Quartz", CreatedDate = new DateTime(2026, 1, 1) },
                new Job { CustomerName = "Second", Material = "Granite", CreatedDate = new DateTime(2026, 1, 2) },
                new Job { CustomerName = "Third", Material = "Marble", CreatedDate = new DateTime(2026, 1, 3) });
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        List<JobResponse> jobs = OkValue(await CreateController(readDb).GetAll());

        Assert.Equal(3, jobs.Count);
        Assert.Equal(["Third", "Second", "First"], jobs.Select(job => job.CustomerName));
        Assert.Equal(["Marble", "Granite", "Quartz"], jobs.Select(job => job.Material));
        Assert.All(jobs, job =>
        {
            Assert.Null(job.Design);
            Assert.Null(job.Quote);
            Assert.Null(job.TotalPrice);
            Assert.Null(job.CurrencyCode);
        });
    }

    [Fact]
    public async Task GetAll_reports_stale_quote_without_modifying_stored_data()
    {
        int id;
        string originalDesign;
        string originalQuote;

        using (AppDbContext db = CreateDb())
        {
            (id, originalQuote) = await CreateDesignedJobAsync(db);
            Job job = db.Jobs.Single(candidate => candidate.Id == id);
            originalDesign = job.DesignJson!;
            job.Material = "Marble";
            db.SaveChanges();
        }

        using (AppDbContext readDb = CreateDb())
        {
            List<JobResponse> jobs = OkValue(await CreateController(readDb).GetAll());
            JobResponse response = jobs.Single(job => job.Id == id);

            Assert.Equal("incomplete", response.QuoteValidation.StoredStatus);
            Assert.Equal("staleQuote", response.QuoteValidation.ReportedStatus);
            Assert.False(response.QuoteValidation.FingerprintMatches);
            Assert.True(response.QuoteValidation.RateCardAvailable);
            Assert.DoesNotContain("staleQuote", response.QuoteValidation.Reasons);
            Assert.Equal(originalDesign, response.Design!.Value.GetRawText());
            Assert.Equal(originalQuote, response.Quote!.Value.GetRawText());
        }

        using AppDbContext verifyDb = CreateDb();
        Job stored = verifyDb.Jobs.Single(job => job.Id == id);
        Assert.Equal("Marble", stored.Material);
        Assert.Equal(originalDesign, stored.DesignJson);
        Assert.Equal(originalQuote, stored.QuoteJson);
    }

    [Fact]
    public async Task GetAll_returns_stored_data_problem_for_invalid_stored_quote()
    {
        int invalidId;

        using (AppDbContext db = CreateDb())
        {
            (invalidId, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(job => job.Id == invalidId).QuoteJson = "{";
            db.SaveChanges();

            db.Jobs.Add(new Job
            {
                CustomerName = "Valid",
                Material = "Quartz",
                CreatedDate = new DateTime(2026, 1, 4)
            });
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        ValidationProblemDetails problem = AssertStoredDataProblem(await CreateController(readDb).GetAll());
        Assert.True(problem.Errors.ContainsKey("storedData"));

        using AppDbContext verifyDb = CreateDb();
        Assert.Equal("{", verifyDb.Jobs.Single(job => job.Id == invalidId).QuoteJson);
        Assert.True(verifyDb.Jobs.Any(job => job.CustomerName == "Valid"));
    }

    [Fact]
    public async Task Updating_a_job_saves_the_changes_and_keeps_its_created_date()
    {
        using AppDbContext db = CreateDb();
        db.Jobs.Add(new Job
        {
            CustomerName = "Rivera",
            Material = "Quartz",
            CreatedDate = new DateTime(2026, 1, 2)
        });
        db.SaveChanges();
        int id = db.Jobs.Single().Id;

        await CreateController(db).Update(id, new UpdateJobRequest
        {
            Id = 123,
            CustomerName = "Rivera",
            Material = "Marble",
            CreatedDate = new DateTime(1999, 1, 1)
        });

        using AppDbContext readDb = CreateDb();
        Job job = readDb.Jobs.Single();
        Assert.Equal("Marble", job.Material);
        Assert.Equal(new DateTime(2026, 1, 2), job.CreatedDate);
    }

    [Fact]
    public async Task Valid_design_is_persisted_as_canonical_design_with_incomplete_quote()
    {
        using AppDbContext db = CreateDb();

        JobResponse response = CreatedValue(await CreateController(db).Create(new SaveJobRequest
        {
            CustomerName = "Rivera",
            Material = "Granite",
            Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
        }));

        Job stored = db.Jobs.Single();
        Assert.Equal(TestFixtures.FixedVectorDesignJson, stored.DesignJson);
        Assert.NotNull(stored.QuoteJson);
        Assert.Null(stored.TotalPrice);
        Assert.Null(stored.CurrencyCode);

        using JsonDocument quote = Quote(response);
        Assert.Equal("incomplete", String(quote.RootElement, "status"));
        Assert.Equal("demoEstimateUnavailable", String(quote.RootElement, "estimateClass"));
        Assert.StartsWith("sha256:", String(quote.RootElement, "fingerprint"));
        Assert.Equal(35m, quote.RootElement.GetProperty("geometry").GetProperty("area").GetProperty("sqFt").GetDecimal());
        Assert.Equal(24m, quote.RootElement.GetProperty("geometry").GetProperty("perimeter").GetProperty("runningFt").GetDecimal());
        Assert.Contains("unclassifiedCorners", Reasons(quote.RootElement));
        Assert.DoesNotContain("sinkCutoutRateUnavailable", Reasons(quote.RootElement));

        JsonElement pricing = quote.RootElement.GetProperty("pricing");
        Assert.Equal(JsonValueKind.Null, pricing.GetProperty("currencyCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, pricing.GetProperty("subtotal").ValueKind);
        Assert.Equal(JsonValueKind.Null, pricing.GetProperty("total").ValueKind);
        Assert.False(quote.RootElement.TryGetProperty("rates", out _));
        Assert.False(quote.RootElement.TryGetProperty("lines", out _));
        Assert.False(quote.RootElement.TryGetProperty("gst", out _));
    }

    [Fact]
    public async Task Get_returns_stored_design_and_quote_unchanged_with_matching_fingerprint()
    {
        string quoteJson;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
            }));
            id = created.Id;
            quoteJson = db.Jobs.Single().QuoteJson!;
        }

        using AppDbContext readDb = CreateDb();
        JobResponse response = OkValue(await CreateController(readDb).Get(id));

        Assert.Equal(TestFixtures.FixedVectorDesignJson, response.Design!.Value.GetRawText());
        Assert.Equal(quoteJson, response.Quote!.Value.GetRawText());
        Assert.Equal("incomplete", response.QuoteValidation.StoredStatus);
        Assert.Equal("incomplete", response.QuoteValidation.ReportedStatus);
        Assert.True(response.QuoteValidation.FingerprintMatches);
        Assert.True(response.QuoteValidation.RateCardAvailable);
    }

    [Fact]
    public async Task Get_reports_stale_quote_without_modifying_stored_data()
    {
        string originalQuoteJson;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
            }));
            id = created.Id;
            originalQuoteJson = db.Jobs.Single().QuoteJson!;
        }

        using (AppDbContext db = CreateDb())
        {
            Job job = db.Jobs.Single();
            job.Material = "Marble";
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        JobResponse response = OkValue(await CreateController(readDb).Get(id));

        Assert.Equal("incomplete", response.QuoteValidation.StoredStatus);
        Assert.Equal("staleQuote", response.QuoteValidation.ReportedStatus);
        Assert.False(response.QuoteValidation.FingerprintMatches);
        Assert.True(response.QuoteValidation.RateCardAvailable);
        Assert.Equal(originalQuoteJson, response.Quote!.Value.GetRawText());
        Assert.Equal(originalQuoteJson, readDb.Jobs.Single().QuoteJson);
        Assert.DoesNotContain("staleQuote", response.QuoteValidation.Reasons);
    }

    [Fact]
    public async Task Get_returns_stored_data_error_for_invalid_design_json()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            db.Jobs.Add(new Job
            {
                CustomerName = "Rivera",
                Material = "Granite",
                CreatedDate = DateTime.UtcNow,
                DesignJson = "{",
                QuoteJson = "{}"
            });
            db.SaveChanges();
            id = db.Jobs.Single().Id;
        }

        using AppDbContext readDb = CreateDb();
        ActionResult<JobResponse> result = await CreateController(readDb).Get(id);

        ObjectResult problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(500, problem.StatusCode);
        Assert.Equal("{", readDb.Jobs.Single().DesignJson);
    }

    [Fact]
    public async Task Get_returns_stored_data_error_for_invalid_quote_json()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            db.Jobs.Add(new Job
            {
                CustomerName = "Rivera",
                Material = "Granite",
                CreatedDate = DateTime.UtcNow,
                DesignJson = TestFixtures.FixedVectorDesignJson,
                QuoteJson = "{"
            });
            db.SaveChanges();
            id = db.Jobs.Single().Id;
        }

        using AppDbContext readDb = CreateDb();
        ActionResult<JobResponse> result = await CreateController(readDb).Get(id);

        ObjectResult problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(500, problem.StatusCode);
        Assert.Equal("{", readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Get_returns_stored_data_error_for_empty_geometry_object()
    {
        int id;
        string invalidQuote;

        using (AppDbContext db = CreateDb())
        {
            (id, string quoteJson) = await CreateDesignedJobAsync(db);
            invalidQuote = MutateQuote(quoteJson, quote => quote["geometry"] = new JsonObject());
            db.Jobs.Single(job => job.Id == id).QuoteJson = invalidQuote;
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        AssertStoredDataProblem(await CreateController(readDb).Get(id));
        Assert.Equal(invalidQuote, readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Get_returns_stored_data_error_for_malformed_fingerprint()
    {
        int id;
        string invalidQuote;

        using (AppDbContext db = CreateDb())
        {
            (id, string quoteJson) = await CreateDesignedJobAsync(db);
            invalidQuote = MutateQuote(quoteJson, quote => quote["fingerprint"] = "x");
            db.Jobs.Single(job => job.Id == id).QuoteJson = invalidQuote;
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        AssertStoredDataProblem(await CreateController(readDb).Get(id));
        Assert.Equal(invalidQuote, readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Get_returns_stored_data_error_for_invalid_timestamp()
    {
        int id;
        string invalidQuote;

        using (AppDbContext db = CreateDb())
        {
            (id, string quoteJson) = await CreateDesignedJobAsync(db);
            invalidQuote = MutateQuote(quoteJson, quote => quote["generatedAtUtc"] = "not-a-timestamp");
            db.Jobs.Single(job => job.Id == id).QuoteJson = invalidQuote;
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        AssertStoredDataProblem(await CreateController(readDb).Get(id));
        Assert.Equal(invalidQuote, readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Get_returns_stored_data_error_for_invalid_reason()
    {
        int id;
        string invalidQuote;

        using (AppDbContext db = CreateDb())
        {
            (id, string quoteJson) = await CreateDesignedJobAsync(db);
            invalidQuote = MutateQuote(
                quoteJson,
                quote => quote["reasons"]!.AsArray().Add("notApprovedInPhase2"));
            db.Jobs.Single(job => job.Id == id).QuoteJson = invalidQuote;
            db.SaveChanges();
        }

        using AppDbContext readDb = CreateDb();
        AssertStoredDataProblem(await CreateController(readDb).Get(id));
        Assert.Equal(invalidQuote, readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Put_with_omitted_design_preserves_design_and_quote()
    {
        string originalDesign;
        string originalQuote;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
            }));
            id = created.Id;
            originalDesign = db.Jobs.Single().DesignJson!;
            originalQuote = db.Jobs.Single().QuoteJson!;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite"
            });
        }

        using AppDbContext readDb = CreateDb();
        Job stored = readDb.Jobs.Single();
        Assert.Equal(originalDesign, stored.DesignJson);
        Assert.Equal(originalQuote, stored.QuoteJson);
    }

    [Fact]
    public async Task Put_with_explicit_null_design_preserves_design_and_quote()
    {
        string originalQuote;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
            }));
            id = created.Id;
            originalQuote = db.Jobs.Single().QuoteJson!;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement("null")
            });
        }

        using AppDbContext readDb = CreateDb();
        Assert.Equal(originalQuote, readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Put_with_existing_design_and_missing_quote_returns_stored_data_error_without_modifying_job()
    {
        int id;
        string originalDesign;
        DateTime originalCreatedDate;

        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            Job job = db.Jobs.Single(candidate => candidate.Id == id);
            originalDesign = job.DesignJson!;
            originalCreatedDate = job.CreatedDate;
            job.QuoteJson = null;
            db.SaveChanges();
        }

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Marble",
                Design = TestFixtures.DesignElement(TestFixtures.SimpleRectangle("90"))
            });

            AssertStoredDataProblem(result);
        }

        using AppDbContext readDb = CreateDb();
        Job stored = readDb.Jobs.Single();
        Assert.Equal("Rivera", stored.CustomerName);
        Assert.Equal("Granite", stored.Material);
        Assert.Equal(originalDesign, stored.DesignJson);
        Assert.Equal(originalCreatedDate, stored.CreatedDate);
        Assert.Null(stored.QuoteJson);
    }

    [Fact]
    public async Task Put_material_change_with_omitted_design_regenerates_quote_and_preserves_design()
    {
        string originalDesign;
        string originalQuote;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
            }));
            id = created.Id;
            originalDesign = db.Jobs.Single().DesignJson!;
            originalQuote = db.Jobs.Single().QuoteJson!;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Marble"
            });
        }

        using AppDbContext readDb = CreateDb();
        Job stored = readDb.Jobs.Single();
        Assert.Equal(originalDesign, stored.DesignJson);
        Assert.NotEqual(originalQuote, stored.QuoteJson);
        Assert.Null(stored.TotalPrice);
        Assert.Null(stored.CurrencyCode);

        JobResponse response = OkValue(await CreateController(readDb).Get(id));
        Assert.True(response.QuoteValidation.FingerprintMatches);
        Assert.Equal("incomplete", response.QuoteValidation.ReportedStatus);
    }

    [Fact]
    public async Task Put_same_explicit_demo_rate_card_with_omitted_design_preserves_quote_when_unchanged()
    {
        string originalQuote;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson)
            }));
            id = created.Id;
            originalQuote = db.Jobs.Single().QuoteJson!;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                RateCardRequest = new RateCardRequest
                {
                    RateCardId = "bengaluru-demo",
                    RateCardVersion = "1"
                }
            });
        }

        using AppDbContext readDb = CreateDb();
        string updatedQuote = readDb.Jobs.Single().QuoteJson!;
        Assert.Equal(originalQuote, updatedQuote);

        using JsonDocument quote = JsonDocument.Parse(updatedQuote);
        JsonElement requested = quote.RootElement.GetProperty("requestedRateCard");
        Assert.Equal("bengaluru-demo", requested.GetProperty("rateCardId").GetString());
        Assert.Equal("1", requested.GetProperty("rateCardVersion").GetString());
        Assert.Equal("resolved", requested.GetProperty("resolutionState").GetString());
    }

    [Fact]
    public async Task Put_replaced_design_without_rate_card_carries_forward_previous_pair()
    {
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.FixedVectorDesignJson),
                RateCardRequest = new RateCardRequest
                {
                    RateCardId = "bengaluru-demo",
                    RateCardVersion = "1"
                }
            }));
            id = created.Id;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.SimpleRectangle("90"))
            });
        }

        using AppDbContext readDb = CreateDb();
        using JsonDocument quote = JsonDocument.Parse(readDb.Jobs.Single().QuoteJson!);
        JsonElement requested = quote.RootElement.GetProperty("requestedRateCard");
        Assert.Equal("bengaluru-demo", requested.GetProperty("rateCardId").GetString());
        Assert.Equal("1", requested.GetProperty("rateCardVersion").GetString());
    }

    [Fact]
    public async Task Put_draft_with_new_rate_card_preserves_metadata_without_incomplete_quote()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite"
            }));
            id = created.Id;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                RateCardRequest = new RateCardRequest
                {
                    RateCardId = "bengaluru-demo",
                    RateCardVersion = "1"
                }
            });
        }

        using AppDbContext readDb = CreateDb();
        Job stored = readDb.Jobs.Single();
        Assert.Null(stored.DesignJson);
        Assert.NotNull(stored.QuoteJson);

        using JsonDocument quote = JsonDocument.Parse(stored.QuoteJson!);
        Assert.Equal("draft", String(quote.RootElement, "status"));
        Assert.Equal("notApplicable", String(quote.RootElement, "estimateClass"));
        Assert.Equal(JsonValueKind.Null, quote.RootElement.GetProperty("fingerprint").ValueKind);
        Assert.Equal(JsonValueKind.Null, quote.RootElement.GetProperty("geometry").ValueKind);
        Assert.Equal("bengaluru-demo", quote.RootElement.GetProperty("requestedRateCard").GetProperty("rateCardId").GetString());
        Assert.Empty(Reasons(quote.RootElement));
    }

    [Fact]
    public async Task Put_draft_without_new_rate_card_preserves_existing_metadata()
    {
        string originalQuote;
        int id;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                RateCardRequest = new RateCardRequest
                {
                    RateCardId = "bengaluru-demo",
                    RateCardVersion = "1"
                }
            }));
            id = created.Id;
            originalQuote = db.Jobs.Single().QuoteJson!;
        }

        using (AppDbContext db = CreateDb())
        {
            await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite"
            });
        }

        using AppDbContext readDb = CreateDb();
        Assert.Equal(originalQuote, readDb.Jobs.Single().QuoteJson);
    }

    [Fact]
    public async Task Put_with_omitted_design_and_invalid_stored_quote_returns_stored_data_error_without_modifying_job()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).QuoteJson = "{";
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Granite"
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_with_explicit_null_design_and_invalid_stored_quote_returns_stored_data_error_without_modifying_job()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).QuoteJson = "{";
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Granite",
                Design = TestFixtures.DesignElement("null")
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_with_omitted_design_and_missing_stored_quote_returns_stored_data_error_without_modifying_job()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).QuoteJson = null;
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Marble"
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_with_omitted_design_and_invalid_stored_design_returns_stored_data_error_without_modifying_job()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).DesignJson = "{";
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Granite"
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_with_omitted_design_and_invalid_stored_material_returns_stored_data_error_without_modifying_job()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).Material = "Soapstone";
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Granite"
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_draft_with_invalid_stored_quote_and_new_rate_card_returns_stored_data_error_without_overwriting()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            db.Jobs.Add(new Job
            {
                CustomerName = "Rivera",
                Material = "Granite",
                CreatedDate = DateTime.UtcNow,
                QuoteJson = "{"
            });
            db.SaveChanges();
            id = db.Jobs.Single().Id;
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                RateCardRequest = new RateCardRequest
                {
                    RateCardId = "bengaluru-demo",
                    RateCardVersion = "1"
                }
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_material_change_with_omitted_design_and_invalid_stored_quote_returns_stored_data_error_without_regenerating()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).QuoteJson = "{";
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Marble"
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Put_rate_card_change_with_omitted_design_and_invalid_stored_design_returns_stored_data_error_without_regenerating()
    {
        int id;
        using (AppDbContext db = CreateDb())
        {
            (id, _) = await CreateDesignedJobAsync(db);
            db.Jobs.Single(candidate => candidate.Id == id).DesignJson = "{";
            db.SaveChanges();
        }

        var before = ReadJobSnapshot(id);

        using (AppDbContext db = CreateDb())
        {
            ActionResult<JobResponse> result = await CreateController(db).Update(id, new UpdateJobRequest
            {
                CustomerName = "Changed",
                Material = "Granite",
                RateCardRequest = new RateCardRequest
                {
                    RateCardId = "bengaluru-demo",
                    RateCardVersion = "1"
                }
            });

            AssertStoredDataProblem(result);
        }

        AssertJobUnchanged(id, before);
    }

    [Fact]
    public async Task Create_with_partial_rate_card_returns_bad_request()
    {
        using AppDbContext db = CreateDb();

        ActionResult<JobResponse> result = await CreateController(db).Create(new SaveJobRequest
        {
            CustomerName = "Rivera",
            Material = "Granite",
            RateCardRequest = new RateCardRequest { RateCardId = "only-id" }
        });

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        ValidationProblemDetails problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.True(problem.Errors.ContainsKey("rateCardRequest"));
        Assert.Empty(db.Jobs);
    }

    [Fact]
    public async Task Create_with_invalid_material_returns_bad_request()
    {
        using AppDbContext db = CreateDb();

        ActionResult<JobResponse> result = await CreateController(db).Create(new SaveJobRequest
        {
            CustomerName = "Rivera",
            Material = "soapstone"
        });

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        ValidationProblemDetails problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.True(problem.Errors.ContainsKey("material"));
    }

    [Fact]
    public async Task Create_with_more_than_six_fractional_digits_returns_bad_request()
    {
        using AppDbContext db = CreateDb();
        string design = TestFixtures.WithRawWidth(TestFixtures.SimpleRectangle(), "84.1234567");

        ActionResult<JobResponse> result = await CreateController(db).Create(new SaveJobRequest
        {
            CustomerName = "Rivera",
            Material = "Granite",
            Design = TestFixtures.DesignElement(design)
        });

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        ValidationProblemDetails problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.True(problem.Errors.ContainsKey("design"));
        Assert.Empty(db.Jobs);
    }

    [Fact]
    public async Task Create_with_unknown_explicit_rate_card_returns_bad_request_without_fallback()
    {
        using AppDbContext db = CreateDb();

        ActionResult<JobResponse> result = await CreateController(db).Create(new SaveJobRequest
        {
            CustomerName = "Rivera",
            Material = "Granite",
            Design = TestFixtures.DesignElement(TestFixtures.SimpleRectangle()),
            RateCardRequest = new RateCardRequest { RateCardId = "unknown", RateCardVersion = "99" }
        });

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        ValidationProblemDetails problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.True(problem.Errors.ContainsKey("rateCardRequest"));
        Assert.Empty(db.Jobs);
    }

    [Fact]
    public async Task Get_does_not_mutate_stored_demo_quote()
    {
        int id;
        string originalQuote;
        decimal? originalTotal;
        string? originalCurrency;

        using (AppDbContext db = CreateDb())
        {
            JobResponse created = CreatedValue(await CreateController(db).Create(new SaveJobRequest
            {
                CustomerName = "Rivera",
                Material = "Granite",
                Design = TestFixtures.DesignElement(TestFixtures.SimpleRectangle())
            }));
            id = created.Id;
            Job stored = db.Jobs.Single();
            originalQuote = stored.QuoteJson!;
            originalTotal = stored.TotalPrice;
            originalCurrency = stored.CurrencyCode;
        }

        using (AppDbContext db = CreateDb())
        {
            JobResponse response = OkValue(await CreateController(db).Get(id));
            Assert.Equal("complete", response.QuoteValidation.ReportedStatus);
            Assert.Equal(12950.00m, response.TotalPrice);
            Assert.Equal("INR", response.CurrencyCode);
        }

        using AppDbContext readDb = CreateDb();
        Job after = readDb.Jobs.Single();
        Assert.Equal(originalQuote, after.QuoteJson);
        Assert.Equal(originalTotal, after.TotalPrice);
        Assert.Equal(originalCurrency, after.CurrencyCode);
    }

    private (string CustomerName, string Material, string? DesignJson, string? QuoteJson, DateTime CreatedDate) ReadJobSnapshot(int id)
    {
        using AppDbContext db = CreateDb();
        Job job = db.Jobs.AsNoTracking().Single(candidate => candidate.Id == id);
        return (job.CustomerName, job.Material, job.DesignJson, job.QuoteJson, job.CreatedDate);
    }

    private void AssertJobUnchanged(
        int id,
        (string CustomerName, string Material, string? DesignJson, string? QuoteJson, DateTime CreatedDate) expected)
    {
        using AppDbContext db = CreateDb();
        Job stored = db.Jobs.AsNoTracking().Single(candidate => candidate.Id == id);

        Assert.Equal(expected.CustomerName, stored.CustomerName);
        Assert.Equal(expected.Material, stored.Material);
        Assert.Equal(expected.DesignJson, stored.DesignJson);
        Assert.Equal(expected.QuoteJson, stored.QuoteJson);
        Assert.Equal(expected.CreatedDate, stored.CreatedDate);
    }

    private static T OkValue<T>(ActionResult<T> result)
    {
        if (result.Result is OkObjectResult ok)
            return Assert.IsType<T>(ok.Value);

        return Assert.IsType<T>(result.Value);
    }

    private static T CreatedValue<T>(ActionResult<T> result)
    {
        CreatedAtActionResult created = Assert.IsType<CreatedAtActionResult>(result.Result);
        return Assert.IsType<T>(created.Value);
    }

    private static JsonDocument Quote(JobResponse response)
    {
        Assert.NotNull(response.Quote);
        return JsonDocument.Parse(response.Quote.Value.GetRawText());
    }

    private static string String(JsonElement root, string name) =>
        root.GetProperty(name).GetString()!;

    private static string[] Reasons(JsonElement root) =>
        root.GetProperty("reasons").EnumerateArray().Select(reason => reason.GetString()!).ToArray();

    private static string MutateQuote(string quoteJson, Action<JsonObject> mutate)
    {
        JsonNode node = JsonNode.Parse(quoteJson)!;
        mutate(node.AsObject());
        return node.ToJsonString();
    }

    private static ValidationProblemDetails AssertStoredDataProblem<T>(ActionResult<T> result)
    {
        ObjectResult problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(500, problem.StatusCode);
        ValidationProblemDetails details = Assert.IsType<ValidationProblemDetails>(problem.Value);
        Assert.True(details.Errors.ContainsKey("storedData"));
        return details;
    }
}
