using SameieHub.Infrastructure.Backup;
using SameieHub.Tests.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>What the migration that adds the power invoice tables does to a database that already holds data (made-up data only).</summary>
public class PowerInvoicesUpgradeTests
{
    private const string PreviousMigration = "AddReadingRoundLinkOrigin";
    private const string ThisMigration = "AddPowerInvoices";

    /// <summary>A database made by version 1, with its housing units, board cases, tasks, meetings, chargers and readings, brought up to the previous migration.</summary>
    private static async Task<SqliteTestDatabase> CreateDatabaseBeforeTheMigrationAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        await database.ExecuteSqlAsync("PRAGMA journal_mode = WAL");
        await database.MigrateToMigrationAsync(PreviousMigration);

        return database;
    }

    [Fact]
    public async Task TheMigration_KeepsEveryRowOfEveryExistingTable_AndAddsOnlyEmptyInvoiceTables()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        var before = await DatabaseDump.TakeAsync(database.DatabasePath, "__EFMigrationsHistory");
        var tablesBefore = await database.QueryTextAsync("SELECT group_concat(name) FROM (SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name)");
        Assert.Contains("MeterReadings", before);
        Assert.EndsWith(PreviousMigration, (await database.GetAppliedMigrationsAsync()).Last());

        await database.UpgradeAsync();

        Assert.Equal(before, await DatabaseDump.TakeAsync(database.DatabasePath, "__EFMigrationsHistory", "PowerInvoices", "PowerInvoiceLines", "PowerInvoiceRevisions"));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
        Assert.EndsWith(ThisMigration, (await database.GetAppliedMigrationsAsync()).Last());
        var tablesAfter = await database.QueryTextAsync("SELECT group_concat(name) FROM (SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name)");
        Assert.Equal(tablesBefore!.Split(',').Concat(["PowerInvoiceLines", "PowerInvoiceRevisions", "PowerInvoices"]).Order(), tablesAfter!.Split(',').Order());
        foreach (var table in new[] { "PowerInvoices", "PowerInvoiceLines", "PowerInvoiceRevisions" })
        {
            Assert.Equal("0", await database.QueryTextAsync($"SELECT COUNT(*) FROM {table}"));
        }
    }

    [Fact]
    public async Task AfterTheMigration_TheDatabaseIsIntact_AndAnInvoiceCanBeRegisteredOnTheOldData()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();

        await database.UpgradeAsync();

        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(database.DatabasePath));
        await database.RestartAsync();
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM ChargingFacilities"));
        var invoice = await database.Invoices.RegisterAsync(PowerInvoiceExamples.SupplyInvoice());
        Assert.Equal([invoice.Id], (await database.Invoices.GetInvoicesAsync()).Select(review => review.Invoice.Id));
    }
}
