using CounterQuote.Api;
using CounterQuote.Api.Data;
using CounterQuote.Api.Models;
using CounterQuote.Api.Pricing;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

string dataFolder = Path.GetFullPath(builder.Configuration["DataFolder"] ?? "data", builder.Environment.ContentRootPath);
Directory.CreateDirectory(dataFolder);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={Path.Combine(dataFolder, "app.db")}"));

var jsonOptions = ApiJsonOptions.Create();
builder.Services.AddControllers(options =>
{
    options.InputFormatters.Clear();
    options.InputFormatters.Add(new StrictJsonInputFormatter(jsonOptions));
})
.AddJsonOptions(options => ApiJsonOptions.Configure(options.JsonSerializerOptions));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<RateCardRegistry>();
builder.Services.AddSingleton<DesignValidator>();
builder.Services.AddSingleton<GeometryCalculator>();
builder.Services.AddSingleton<DesignPersistenceMapper>();
builder.Services.AddSingleton<QuoteFingerprintService>();
builder.Services.AddSingleton<QuoteSnapshotFactory>();

var app = builder.Build();
_ = app.Services.GetRequiredService<RateCardRegistry>();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();

    if (!db.Jobs.Any())
    {
        db.Jobs.AddRange(
            new Job { CustomerName = "Sample: Kitchen", Material = "Granite", CreatedDate = DateTime.UtcNow },
            new Job { CustomerName = "Sample: Bathroom", Material = "Quartz", CreatedDate = DateTime.UtcNow });
        db.SaveChanges();
    }
}

app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.Run();
