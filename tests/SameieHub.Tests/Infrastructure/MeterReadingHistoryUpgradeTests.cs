using System.Text.RegularExpressions;
using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;

namespace SameieHub.Tests.Infrastructure;

/// <summary>What the migration to correction history does to a database made by version 1 (made-up data only).</summary>
public class MeterReadingHistoryUpgradeTests
{
    private static readonly Regex StoredGuid = new("^[0-9A-F]{8}-[0-9A-F]{4}-4[0-9A-F]{3}-[89AB][0-9A-F]{3}-[0-9A-F]{12}$");

    private static async Task<SqliteTestDatabase> CreateV1DatabaseAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));

        return database;
    }

    private static async Task<string[]> ColumnAsync(SqliteTestDatabase database, string table, string column)
    {
        var values = await database.QueryTextAsync($"SELECT group_concat(value, ',') FROM (SELECT {column} AS value FROM {table} ORDER BY Id)");

        return values!.Split(',');
    }

    [Theory]
    [InlineData("Meters", 9)]
    [InlineData("MeterReadings", 44)]
    public async Task Upgrading_GivesEveryExistingRowItsOwnPublicId(string table, int rows)
    {
        await using var database = await CreateV1DatabaseAsync();

        await database.UpgradeAsync();

        var ids = await ColumnAsync(database, table, "PublicId");
        Assert.Equal(rows, ids.Length);
        Assert.All(ids, id => Assert.Matches(StoredGuid, id));
        Assert.Equal(rows, ids.Distinct().Count());
    }

    [Fact]
    public async Task ThePublicIds_AreReadByTheProgramAndDoNotChangeAtTheNextStart()
    {
        await using var database = await CreateV1DatabaseAsync();
        await database.UpgradeAsync();
        var stored = await ColumnAsync(database, "MeterReadings", "PublicId");

        await database.RestartAsync();

        var readings = await database.Charging.GetAllReadingsAsync();
        Assert.Equal(stored, readings.OrderBy(reading => reading.Id).Select(reading => reading.PublicId.ToString().ToUpperInvariant()));
        Assert.All(readings, reading => Assert.False(reading.IsDeleted));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadingRevisions"));
    }

    [Fact]
    public async Task AnOldReading_CanBeCorrectedAndDeletedWithHistoryAfterTheUpgrade()
    {
        await using var database = await CreateV1DatabaseAsync();
        await database.UpgradeAsync();
        var main = (await database.Charging.GetMainMeterAsync())!;
        var latest = (await database.Charging.GetReadingsAsync(main.Id))[^1];

        await database.Charging.CorrectReadingAsync(
            latest.Id, new MeterReadingDetails { ReadAt = latest.ReadAt, Kwh = latest.Kwh + 0.000001m }, "Fiktiv retting");
        await database.Charging.DeleteReadingAsync(latest.Id, "Fiktiv sletting");

        var history = (await database.Charging.GetReadingHistoryAsync(main.Id)).Single();
        Assert.Equal(latest.PublicId, history.Reading.PublicId);
        Assert.Equal(latest.Kwh, history.Revisions[0].Kwh);
        Assert.Equal(latest.Kwh + 0.000001m, history.Reading.Kwh);
        Assert.Equal("44", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadings"));
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(database.DatabasePath));
    }

    [Fact]
    public async Task TheUpgrade_KeepsACopyOfTheDatabaseFromBeforeIt()
    {
        await using var database = await CreateV1DatabaseAsync();
        var folder = Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, "pre-migration");

        await database.UpgradeAsync();

        var copy = Assert.Single(Directory.GetFiles(folder, "*.db"));
        Assert.Equal("44", await DatabaseTestFiles.ScalarAsync(copy, "SELECT COUNT(*) FROM MeterReadings"));
        Assert.Equal("0", await DatabaseTestFiles.ScalarAsync(copy, "SELECT COUNT(*) FROM pragma_table_info('MeterReadings') WHERE name = 'PublicId'"));
    }
}
