using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;
using SameieHub.Infrastructure.Persistence;

namespace SameieHub.Tests.Infrastructure;

/// <summary>
/// Upgrades a database made by version 1 to the schema of this version. The database is built from
/// <c>Fixtures/v1.0.0-kodehode.sql</c>, which was written by the code of that tag and holds only made-up data.
/// </summary>
public class V1UpgradeTests
{
    internal static readonly string[] V1Migrations =
    [
        "20261117121842_InitialCreate",
        "20261117130611_AddHousingUnitDetails",
        "20261118120607_AddBoardCases",
        "20261118130406_AddBoardCaseDecisionDate",
        "20261119083132_AddTaskItems",
        "20261120091703_AddChargingFacility",
        "20261201111216_AddMeetings"
    ];

    private const string SchemaQuery =
        "SELECT group_concat(sql, ';') FROM (SELECT replace(sql, char(13), '') AS sql FROM sqlite_master "
        + "WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite_%' ORDER BY type, name)";

    private static async Task<SqliteTestDatabase> CreateV1DatabaseAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        await database.ExecuteSqlAsync("PRAGMA journal_mode = WAL");

        return database;
    }

    [Fact]
    public async Task TheV1Database_HasTheSevenMigrationsOfVersion1()
    {
        await using var database = await CreateV1DatabaseAsync();

        Assert.Equal(V1Migrations, await database.GetAppliedMigrationsAsync());
        Assert.Equal(V1Migrations, database.GetKnownMigrations().Take(V1Migrations.Length));
    }

    /// <summary>Fails if a migration that version 1 has already applied to real databases is changed afterwards.</summary>
    [Fact]
    public async Task TheMigrationsOfVersion1_StillProduceExactlyTheSchemaOfVersion1()
    {
        await using var fromTag = await CreateV1DatabaseAsync();
        await using var fromThisCode = await SqliteTestDatabase.CreateUnmigratedAsync();
        await fromThisCode.MigrateToMigrationAsync("AddMeetings");

        Assert.Equal(await fromTag.QueryTextAsync(SchemaQuery), await fromThisCode.QueryTextAsync(SchemaQuery));
    }

    [Fact]
    public async Task Upgrading_KeepsEveryRowAndColumnOfVersion1()
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await ReadColumnsAsync(database);
        var before = await ReadRowsAsync(database.QueryTextAsync, columns);

        await database.UpgradeAsync();

        Assert.Equal(before, await ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal(V1Migrations, (await database.GetAppliedMigrationsAsync()).Take(V1Migrations.Length));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(database.DatabasePath));
    }

    /// <summary>A table that is in the way makes the migration to reading history fail after it has already changed something.</summary>
    [Fact]
    public async Task AnUpgradeThatFailsHalfWay_LeavesTheDatabaseAsItWasAndCanBeRunAgain()
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await ReadColumnsAsync(database);
        var before = await ReadRowsAsync(database.QueryTextAsync, columns);
        await database.ExecuteSqlAsync("CREATE TABLE MeterReadingRevisions (InTheWay INTEGER)");

        var exception = await Assert.ThrowsAsync<DatabaseUpgradeException>(() => database.UpgradeAsync());

        Assert.Equal(DatabaseUpgradeFailure.MigrationFailed, exception.Reason);
        Assert.True(exception.LiveDatabaseVerified);
        Assert.True(File.Exists(exception.BackupPath));
        Assert.Equal(before, await ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal(V1Migrations, await database.GetAppliedMigrationsAsync());
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM pragma_table_info('MeterReadings') WHERE name IN ('PublicId', 'DeletedAt')"));

        await database.ExecuteSqlAsync("DROP TABLE MeterReadingRevisions");
        database.Clock.Advance(TimeSpan.FromMinutes(1));
        await database.UpgradeAsync();

        Assert.Equal(before, await ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task AfterTheUpgrade_UnitsCasesAndTasksAreReadWithTheirRelations()
    {
        await using var database = await CreateV1DatabaseAsync();

        await database.UpgradeAsync();

        var units = await database.Service.GetAllAsync();
        var boardCases = await database.BoardCases.GetAllAsync();
        var tasks = await database.Tasks.GetAllAsync();
        Assert.Equal(8, units.Count);
        Assert.Equal(12, boardCases.Count);
        Assert.Equal(21, tasks.Count);

        var unitIds = units.Select(unit => unit.Id).ToHashSet();
        var caseIds = boardCases.Select(boardCase => boardCase.Id).ToHashSet();
        Assert.Contains(boardCases, boardCase => boardCase.HousingUnitId != null);
        Assert.Contains(tasks, task => task.HousingUnitId != null);
        Assert.Contains(tasks, task => task.BoardCaseId != null);
        Assert.All(tasks.Where(task => task.HousingUnitId != null), task => Assert.Contains(task.HousingUnitId!.Value, unitIds));
        Assert.All(tasks.Where(task => task.BoardCaseId != null), task => Assert.Contains(task.BoardCaseId!.Value, caseIds));
    }

    [Fact]
    public async Task AfterTheUpgrade_MeetingsAreReadWithTheirContentAndLinks()
    {
        await using var database = await CreateV1DatabaseAsync();

        await database.UpgradeAsync();

        var meetings = await database.Meetings.GetAllAsync();
        Assert.Equal(2, meetings.Count);
        var approved = meetings.Single(meeting => meeting.Status == MeetingStatus.Approved);
        var content = (await database.Meetings.GetContentAsync(approved.Id))!;

        Assert.Equal("Styremøte i Fiktivdalen", content.Meeting.Title);
        Assert.Equal(new TimeOnly(18, 30), content.Meeting.StartTime);
        Assert.Equal(["Fiktivt gjerde", "Eventuelt"], content.AgendaItems.Select(item => item.Title));
        Assert.True(content.Attendees.Single().HasVotingRight);

        var decision = content.Decisions.Single();
        Assert.Equal(DecisionResult.Adopted, decision.Result);
        Assert.NotNull(await database.BoardCases.GetByIdAsync(content.AgendaItems[0].BoardCaseId!.Value));
        Assert.NotNull(await database.BoardCases.GetByIdAsync(decision.BoardCaseId!.Value));

        var snapshot = content.MinutesVersions.Single().ReadSnapshot();
        Assert.Equal("Fiktivt referat.\nLinje to med ' apostrof.", snapshot.Minutes);

        var followUp = content.FollowUps.Single();
        Assert.Equal(decision.Id, followUp.MeetingDecisionId);
        Assert.Equal("Kjøp maling til det fiktive gjerdet", (await database.Tasks.GetByIdAsync(followUp.TaskItemId))!.Title);
    }

    [Fact]
    public async Task AfterTheUpgrade_ChargingIsReadAndCanBeReconciled()
    {
        await using var database = await CreateV1DatabaseAsync();

        await database.UpgradeAsync();

        Assert.NotNull(await database.Charging.GetFacilityAsync());
        var chargers = await database.Charging.GetChargersAsync();
        var meters = await database.Charging.GetMetersAsync();
        var readings = await database.Charging.GetAllReadingsAsync();
        Assert.Equal(8, chargers.Count);
        Assert.Equal(9, meters.Count);
        Assert.Equal(44, readings.Count);

        var unitIds = (await database.Service.GetAllAsync()).Select(unit => unit.Id).ToHashSet();
        var meterIds = meters.Select(meter => meter.Id).ToHashSet();
        Assert.All(chargers, charger => Assert.Contains(charger.HousingUnitId, unitIds));
        Assert.All(readings, reading => Assert.Contains(reading.MeterId, meterIds));
        Assert.All(chargers, charger => Assert.Single(meters, meter => meter.EvChargerId == charger.Id));
        Assert.NotNull(await database.Charging.ReconcileLatestPeriodAsync());
    }

    internal static async Task<Dictionary<string, string>> ReadColumnsAsync(SqliteTestDatabase database)
    {
        var tables = await database.QueryTextAsync(
            "SELECT group_concat(name) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '__EF%'");

        var columns = new Dictionary<string, string>();
        foreach (var table in tables!.Split(','))
        {
            var names = await database.QueryTextAsync($"SELECT group_concat('quote(\"' || name || '\")', ' || '','' || ') FROM pragma_table_info('{table}')");
            columns.Add(table, names!);
        }

        Assert.Equal(13, columns.Count);

        return columns;
    }

    /// <summary>Every row as text, using only the columns version 1 had, so that columns added later do not disturb the comparison.</summary>
    internal static async Task<List<string>> ReadRowsAsync(Func<string, Task<string?>> query, Dictionary<string, string> columns)
    {
        var rows = new List<string>();
        foreach (var (table, values) in columns)
        {
            var content = await query($"SELECT group_concat(line, char(10)) FROM (SELECT {values} AS line FROM \"{table}\" ORDER BY rowid)");
            Assert.False(string.IsNullOrEmpty(content), $"The version 1 database has no rows in {table}.");
            rows.Add($"{table}:\n{content}");
        }

        return rows;
    }
}
