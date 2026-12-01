using CounterQuote.Api.Data;
using CounterQuote.Api.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CounterQuote.Api.Tests;

public sealed class MigrationTests : IDisposable
{
    private const string InitialMigration = "20261124232709_Initial";
    private const string Phase2Migration = "20261130100849_AddCountertopDesignAndQuoteFields";
    private const string CustomerName = "Rivera";
    private const string Material = "Quartz";
    private const string CreatedDateText = "2026-01-02 03:04:05.0000000";

    private static readonly string[] OriginalColumns =
    [
        "Id",
        "CustomerName",
        "Material",
        "CreatedDate"
    ];

    private static readonly string[] AddedColumns =
    [
        "DesignJson",
        "QuoteJson",
        "TotalPrice",
        "CurrencyCode"
    ];

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public MigrationTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void Phase2_migration_preserves_legacy_rows_and_rollback_removes_only_new_columns()
    {
        int id;

        using (AppDbContext db = CreateDb())
        {
            db.Database.Migrate(InitialMigration);
            AssertColumns(OriginalColumns, AddedColumns);
        }

        id = InsertLegacyJob();
        ReadLegacyRow();

        using (AppDbContext db = CreateDb())
        {
            db.Database.Migrate(Phase2Migration);
            AssertColumns([.. OriginalColumns, .. AddedColumns], []);

            Job job = db.Jobs.AsNoTracking().Single(candidate => candidate.Id == id);
            Assert.Equal(id, job.Id);
            Assert.Equal(CustomerName, job.CustomerName);
            Assert.Equal(Material, job.Material);
            Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), job.CreatedDate);
            Assert.Null(job.DesignJson);
            Assert.Null(job.QuoteJson);
            Assert.Null(job.TotalPrice);
            Assert.Null(job.CurrencyCode);
        }

        AssertLegacyRowUnchanged(id);

        using (AppDbContext db = CreateDb())
        {
            db.Database.Migrate(InitialMigration);
            AssertColumns(OriginalColumns, AddedColumns);
        }

        AssertLegacyRowUnchanged(id);
    }

    private AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private int InsertLegacyJob()
    {
        using (var command = _connection.CreateCommand())
        {
            command.CommandText =
                "INSERT INTO Jobs (CustomerName, Material, CreatedDate) " +
                "VALUES ($customerName, $material, $createdDate)";
            command.Parameters.AddWithValue("$customerName", CustomerName);
            command.Parameters.AddWithValue("$material", Material);
            command.Parameters.AddWithValue("$createdDate", CreatedDateText);
            command.ExecuteNonQuery();
        }

        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "SELECT last_insert_rowid()";
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    private void AssertColumns(string[] expected, string[] forbidden)
    {
        var columns = new List<string>();

        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info('Jobs')";
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
                columns.Add(reader.GetString(1));
        }

        Assert.Equal(expected.Length, columns.Count);
        foreach (string column in expected)
            Assert.Contains(column, columns);
        foreach (string column in forbidden)
            Assert.DoesNotContain(column, columns);
    }

    private void AssertLegacyRowUnchanged(int expectedId)
    {
        (int id, string customerName, string material, string createdDate) = ReadLegacyRow();

        Assert.Equal(expectedId, id);
        Assert.Equal(CustomerName, customerName);
        Assert.Equal(Material, material);
        Assert.Equal(CreatedDateText, createdDate);
    }

    private (int Id, string CustomerName, string Material, string CreatedDate) ReadLegacyRow()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Id, CustomerName, Material, CreatedDate FROM Jobs";
        using SqliteDataReader reader = command.ExecuteReader();

        Assert.True(reader.Read());
        var row = (
            Id: reader.GetInt32(0),
            CustomerName: reader.GetString(1),
            Material: reader.GetString(2),
            CreatedDate: reader.GetString(3));

        Assert.False(reader.Read());
        return row;
    }
}
