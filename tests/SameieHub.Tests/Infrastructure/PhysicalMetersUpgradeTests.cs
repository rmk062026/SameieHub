using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;
using SameieHub.Tests.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>
/// What the migration to physical meters does to a database made by version 1, and to one with corrections and deletions
/// made after the migration to reading history (made-up data only).
/// </summary>
public class PhysicalMetersUpgradeTests
{
    private const string PreviousMigration = "AddMeterReadingHistory";

    private static async Task<SqliteTestDatabase> CreateV1DatabaseAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        await database.ExecuteSqlAsync("PRAGMA journal_mode = WAL");

        return database;
    }

    /// <summary>
    /// A database as the program before this migration left it: upgraded from version 1, with a corrected reading, a
    /// deleted reading and their revisions. The rows are written as SQL, because this program already expects more columns.
    /// </summary>
    private static async Task<SqliteTestDatabase> CreateDatabaseWithHistoryAsync()
    {
        var database = await CreateV1DatabaseAsync();
        await database.MigrateToMigrationAsync(PreviousMigration);
        await database.ExecuteSqlAsync(
            "INSERT INTO MeterReadingRevisions (ReadingId, ReadingPublicId, MeterId, RevisionNumber, ChangeKind, ReadAt, Kwh, Notes, ChangedAt, Reason) "
            + "SELECT Id, PublicId, MeterId, 1, 'Corrected', ReadAt, '1.000001', NULL, '2026-12-02 10:00:00', 'Fiktiv retting' FROM MeterReadings WHERE Id = 1;"
            + "INSERT INTO MeterReadingRevisions (ReadingId, ReadingPublicId, MeterId, RevisionNumber, ChangeKind, ReadAt, Kwh, Notes, ChangedAt, Reason) "
            + "SELECT Id, PublicId, MeterId, 1, 'Deleted', ReadAt, Kwh, Notes, '2026-12-02 11:00:00', 'Fiktiv sletting' FROM MeterReadings WHERE Id = 2;"
            + "UPDATE MeterReadings SET DeletedAt = '2026-12-02 11:00:00' WHERE Id = 2");

        return database;
    }

    /// <summary>Every row of the meter tables as the program before this migration stored them.</summary>
    private static async Task<string?> OldRowsAsync(SqliteTestDatabase database)
    {
        const string meters = "SELECT group_concat(line, char(10)) FROM (SELECT Id || ' ' || PublicId || ' ' || ChargingFacilityId || ' ' || Kind"
            + " || ' ' || ifnull(EvChargerId, '-') || ' ' || ifnull(CabinetNumber, '-') || ' ' || Name || ' ' || ifnull(Notes, '-') || ' ' || CreatedAt AS line"
            + " FROM Meters ORDER BY Id)";
        const string readings = "SELECT group_concat(line, char(10)) FROM (SELECT Id || ' ' || PublicId || ' ' || MeterId || ' ' || ReadAt || ' ' || Kwh"
            + " || ' ' || RegisteredAt || ' ' || UpdatedAt || ' ' || ifnull(Notes, '-') || ' ' || ifnull(DeletedAt, '-') AS line FROM MeterReadings ORDER BY Id)";
        const string revisions = "SELECT group_concat(line, char(10)) FROM (SELECT Id || ' ' || ReadingId || ' ' || ReadingPublicId || ' ' || MeterId"
            + " || ' ' || RevisionNumber || ' ' || ChangeKind || ' ' || ReadAt || ' ' || Kwh || ' ' || ifnull(Notes, '-') || ' ' || ChangedAt || ' ' || Reason AS line"
            + " FROM MeterReadingRevisions ORDER BY Id)";

        return await database.QueryTextAsync(meters) + "\n" + await database.QueryTextAsync(readings) + "\n" + await database.QueryTextAsync(revisions);
    }

    private static async Task AssertNothingIsInventedAsync(SqliteTestDatabase database)
    {
        Assert.Equal("0", await database.QueryTextAsync(
            "SELECT COUNT(*) FROM Meters WHERE SerialNumber IS NOT NULL OR InstalledAt IS NOT NULL OR RetiredAt IS NOT NULL"));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReplacements"));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterExternalIds"));
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(database.DatabasePath));
    }

    [Fact]
    public async Task UpgradingFromTheHistoryMigration_KeepsEveryRowAndPublicId_AndInventsNothing()
    {
        await using var database = await CreateDatabaseWithHistoryAsync();
        var before = await OldRowsAsync(database);

        await database.UpgradeAsync();

        Assert.Equal(before, await OldRowsAsync(database));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
        await AssertNothingIsInventedAsync(database);
    }

    [Fact]
    public async Task UpgradingFromVersion1_InventsNoInformationAboutTheMeters()
    {
        await using var database = await CreateV1DatabaseAsync();

        await database.UpgradeAsync();

        Assert.Equal("9", await database.QueryTextAsync("SELECT COUNT(*) FROM Meters"));
        Assert.Equal("44", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadings"));
        await AssertNothingIsInventedAsync(database);
    }

    [Fact]
    public async Task StartingAgainAfterTheUpgrade_ChangesNothingAndMakesNoNewCopy()
    {
        await using var database = await CreateDatabaseWithHistoryAsync();
        await database.UpgradeAsync();
        var before = await OldRowsAsync(database);
        var copies = Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, "pre-migration");
        var copy = Assert.Single(Directory.GetFiles(copies, "*.db"));

        database.Clock.Advance(TimeSpan.FromMinutes(1));
        await database.UpgradeAsync();
        await database.RestartAsync();

        Assert.Equal(before, await OldRowsAsync(database));
        Assert.Equal([copy], Directory.GetFiles(copies, "*.db"));
        Assert.Equal("0", await DatabaseTestFiles.ScalarAsync(copy, "SELECT COUNT(*) FROM pragma_table_info('Meters') WHERE name = 'RetiredAt'"));
    }

    [Fact]
    public async Task AFailingUpgrade_LeavesTheMetersAsTheyWereAndCanBeRunAgain()
    {
        await using var database = await CreateDatabaseWithHistoryAsync();
        var before = await OldRowsAsync(database);
        await database.ExecuteSqlAsync("CREATE TABLE MeterReplacements (InTheWay INTEGER)");

        await Assert.ThrowsAsync<SameieHub.Infrastructure.Persistence.DatabaseUpgradeException>(() => database.UpgradeAsync());

        Assert.Equal(before, await OldRowsAsync(database));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM pragma_table_info('Meters') WHERE name = 'RetiredAt'"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM sqlite_master WHERE name = 'IX_Meters_EvChargerId'"));

        await database.ExecuteSqlAsync("DROP TABLE MeterReplacements");
        database.Clock.Advance(TimeSpan.FromMinutes(1));
        await database.UpgradeAsync();

        Assert.Equal(before, await OldRowsAsync(database));
        await AssertNothingIsInventedAsync(database);
    }

    [Fact]
    public async Task AMeterFromVersion1_CanBeReplacedAndItsReadingsKeepTheirIdentity()
    {
        await using var database = await CreateV1DatabaseAsync();
        await database.UpgradeAsync();
        var charger = (await database.Charging.GetChargersAsync())[0];
        var old = (await database.Charging.GetSubMeterAsync(charger.Id))!;
        var readings = await database.Charging.GetReadingsAsync(old.Id);
        var latest = readings[^1];

        var replacement = await database.MeterRegister.ReplaceMeterAsync(
            old.Id, InMemoryMeterRegister.Details(latest.ReadAt.AddDays(1), latest.Kwh + 10m, 0m));

        var after = await database.Charging.GetReadingsAsync(old.Id);
        Assert.Equal(
            readings.Select(reading => (reading.PublicId, reading.ReadAt, reading.Kwh)),
            after.Take(readings.Count).Select(reading => (reading.PublicId, reading.ReadAt, reading.Kwh)));
        Assert.Equal(old.PublicId, (await database.MeterRepository.GetByIdAsync(old.Id))!.PublicId);
        Assert.Equal(replacement.NewMeterId, (await database.Charging.GetSubMeterAsync(charger.Id))!.Id);
    }
}
