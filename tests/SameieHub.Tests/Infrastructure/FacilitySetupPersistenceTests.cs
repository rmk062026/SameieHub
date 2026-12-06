using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;
using SameieHub.Tests.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Statements of the sub meter count in SQLite, and the migration that adds them (made-up data only).</summary>
public class FacilitySetupPersistenceTests
{
    private const string PreviousMigration = "AddPhysicalMeters";

    private static async Task<SqliteTestDatabase> CreateDatabaseBeforeTheMigrationAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        await database.ExecuteSqlAsync("PRAGMA journal_mode = WAL");
        await database.MigrateToMigrationAsync(PreviousMigration);

        return database;
    }

    private static Task<string?> MeterRowsAsync(SqliteTestDatabase database)
    {
        return database.QueryTextAsync(
            "SELECT group_concat(line, char(10)) FROM (SELECT Id || ' ' || PublicId || ' ' || ChargingFacilityId || ' ' || Kind"
            + " || ' ' || ifnull(EvChargerId, '-') || ' ' || ifnull(CabinetNumber, '-') || ' ' || Name || ' ' || ifnull(SerialNumber, '-')"
            + " || ' ' || ifnull(InstalledAt, '-') || ' ' || ifnull(RetiredAt, '-') AS line FROM Meters ORDER BY Id)");
    }

    // The migration

    [Fact]
    public async Task UpgradingADatabaseWithEightSubMeters_KeepsEveryMeterAndAddsOneUncheckedStatement()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        var metersBefore = await MeterRowsAsync(database);
        var readingsBefore = await database.QueryTextAsync("SELECT COUNT(*) || ' ' || SUM(Id) FROM MeterReadings");

        await database.UpgradeAsync();

        Assert.Equal(metersBefore, await MeterRowsAsync(database));
        Assert.Equal(readingsBefore, await database.QueryTextAsync("SELECT COUNT(*) || ' ' || SUM(Id) FROM MeterReadings"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM FacilitySetups"));
        Assert.Equal(
            "8|TransferredFromVersion1|NULL",
            await database.QueryTextAsync("SELECT SubMeterCount || '|' || Source || '|' || ifnull(PhysicallyVerifiedAt, 'NULL') FROM FacilitySetups"));
        var statement = Assert.Single(await database.Charging.GetFacilitySetupsAsync());
        Assert.Equal(MeterReading.MinReadAt, statement.ValidFrom);
        Assert.False(statement.IsPhysicallyVerified);
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(database.DatabasePath));
    }

    [Fact]
    public async Task UpgradingADatabaseWithAnotherNumberOfSubMeters_InventsNoStatement()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        await database.ExecuteSqlAsync(
            "UPDATE Meters SET InstalledAt = '2026-01-01 00:00:00', RetiredAt = '2026-01-01 00:00:00' "
            + "WHERE Id = (SELECT MAX(Id) FROM Meters WHERE Kind = 'Sub')");

        await database.UpgradeAsync();

        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM FacilitySetups"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
    }

    [Fact]
    public async Task UpgradingAnEmptyFacility_InventsNoStatement()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();

        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM FacilitySetups"));
    }

    [Fact]
    public async Task AfterTheMigration_ACabinetAboveTwoIsAccepted_AndZeroIsStillRefused()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        await database.UpgradeAsync();
        var meterId = await database.QueryTextAsync("SELECT MIN(Id) FROM Meters WHERE Kind = 'Sub'");

        await database.ExecuteSqlAsync($"UPDATE Meters SET CabinetNumber = 3 WHERE Id = {meterId}");

        Assert.Equal("3", await database.QueryTextAsync($"SELECT CabinetNumber FROM Meters WHERE Id = {meterId}"));
        await Assert.ThrowsAnyAsync<Exception>(() => database.ExecuteSqlAsync($"UPDATE Meters SET CabinetNumber = 100 WHERE Id = {meterId}"));
        await Assert.ThrowsAnyAsync<Exception>(() => database.ExecuteSqlAsync($"UPDATE Meters SET CabinetNumber = 0 WHERE Id = {meterId}"));
    }

    [Fact]
    public async Task StartingAgainAfterTheMigration_AddsNoSecondStatement()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        await database.UpgradeAsync();

        database.Clock.Advance(TimeSpan.FromMinutes(1));
        await database.UpgradeAsync();
        await database.RestartAsync();

        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM FacilitySetups"));
    }

    [Fact]
    public async Task ReplacementsAndCorrectionsMadeBeforeTheMigration_AreKept()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        await database.UpgradeAsync();
        var charger = (await database.Charging.GetChargersAsync())[0];
        var old = (await database.Charging.GetSubMeterAsync(charger.Id))!;
        var latest = (await database.Charging.GetReadingsAsync(old.Id))[^1];
        await database.Charging.CorrectReadingAsync(latest.Id, new MeterReadingDetails { ReadAt = latest.ReadAt, Kwh = latest.Kwh + 1m }, "Fiktiv retting");
        await database.MeterRegister.ReplaceMeterAsync(old.Id, InMemoryMeterRegister.Details(latest.ReadAt.AddDays(1), latest.Kwh + 10m, 0m));
        var metersBefore = await MeterRowsAsync(database);

        await database.RestartAsync();

        Assert.Equal(metersBefore, await MeterRowsAsync(database));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReplacements"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM FacilitySetups"));
    }

    // The statements

    [Fact]
    public async Task AStatement_IsStoredWithEveryValue_AndAnEarlierOneIsNeverChanged()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, chargerCount: 2, statedCount: 2);
        var checkedAt = ChargingSetup.At(3);

        await database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(2), 3, checkedAt, "Talt opp i skapene");

        var all = await database.Charging.GetFacilitySetupsAsync();
        Assert.Equal([2, 3], all.Select(setup => setup.SubMeterCount));
        var latest = all[1];
        Assert.Equal((ChargingSetup.At(2), checkedAt, "Talt opp i skapene", FacilitySetupSource.Entered),
            (latest.ValidFrom, latest.PhysicallyVerifiedAt, latest.Reason, latest.Source));
        Assert.Equal(ChargingSetup.Now, latest.ConfirmedAt);
        Assert.Equal(MeterReading.MinReadAt, all[0].ValidFrom);
    }

    [Fact]
    public async Task TwoStatementsAtTheSameTime_AreBothKept_AndTheLaterOneHolds()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, chargerCount: 2, statedCount: 2);
        await database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(2), 3, null, "Første");
        await database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(2), 4, null, "Andre");

        var overview = await database.Charging.GetFacilityOverviewAsync();

        Assert.Equal(4, overview.CurrentSetup!.SubMeterCount);
        Assert.Equal(3, overview.History.Count);
        Assert.Single(overview.History, row => row.IsSuperseded);
    }

    [Fact]
    public async Task TheOverview_SeparatesUnitsChargersMetersAndTheCheckedCount()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, chargerCount: 3, statedCount: 3);
        await database.Service.RegisterAsync("Uten lader 9");
        await database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(1), 4, ChargingSetup.At(1), "Fire målere talt");

        var overview = await database.Charging.GetFacilityOverviewAsync();

        Assert.Equal((4, 3, 3), (overview.HousingUnitCount, overview.ChargerCount, overview.RegisteredSubMeterCount));
        Assert.Equal(SubMeterCountStatus.FewerRegistered, overview.Status);
        Assert.Equal(1, overview.Deviation);
        Assert.True(overview.CheckedCountDiffersFromRegistered);
    }

    [Fact]
    public async Task AFailingStatement_StoresNothing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, chargerCount: 1, statedCount: 1);

        await Assert.ThrowsAsync<ArgumentException>(() => database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(1), -1, null, "Feil"));
        await Assert.ThrowsAsync<ArgumentException>(() => database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(1), 1, null, " "));
        await Assert.ThrowsAsync<ArgumentException>(() => database.Charging.RegisterFacilitySetupAsync(ChargingSetup.Now.AddDays(1), 1, null, "Fremtid"));

        Assert.Single(await database.Charging.GetFacilitySetupsAsync());
    }

    [Fact]
    public async Task Reconciling_UsesTheStatementThatHeldInThePeriod_AndReadingsAreNotTouched()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, chargerCount: 2, statedCount: 2);
        var main = setup.MainMeter;
        foreach (var meter in setup.SubMeters)
        {
            await database.Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(20), Kwh = 10m });
            await database.Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(10), Kwh = 30m });
        }

        await database.Charging.RegisterReadingAsync(main.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(20), Kwh = 100m });
        await database.Charging.RegisterReadingAsync(main.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(10), Kwh = 200m });
        await database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(5), 3, null, "Ny måler skal komme");

        var result = await database.Charging.ReconcileAsync(ChargingSetup.At(20), ChargingSetup.At(10));

        Assert.True(result.IsComplete);
        Assert.Equal(2, result.ExpectedSubMeterCount);
        Assert.Equal(60m, result.Difference);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task N1_AFacilityWithTheStatedNumberOfMeters_ReconcilesCompletelyInSqlite(int meters)
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, chargerCount: meters, statedCount: meters);
        await database.Charging.RegisterReadingAsync(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(20), Kwh = 100m });
        await database.Charging.RegisterReadingAsync(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(10), Kwh = 1000m });
        foreach (var meter in setup.SubMeters)
        {
            await database.Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(20), Kwh = 10m });
            await database.Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(10), Kwh = 30m });
        }

        var result = await database.Charging.ReconcileAsync(ChargingSetup.At(20), ChargingSetup.At(10));

        Assert.True(result.IsComplete);
        Assert.Equal((meters, meters, 0), (result.ExpectedSubMeterCount, result.ReadSubMeterCount, result.MissingSubMeterCount));
        Assert.Equal(900m - 20m * meters, result.Difference);
        Assert.False(result.IsCountPhysicallyVerified);
    }

    // Two registrations at the same time

    [Fact]
    public async Task ManyStatementsRegisteredAtTheSameTime_AreAllStoredWithDistinctIds_AndOneAlwaysHolds()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, chargerCount: 1, statedCount: 1);
        var sameTime = ChargingSetup.At(2);

        await Task.WhenAll(Enumerable.Range(2, 8).Select(count =>
            database.Charging.RegisterFacilitySetupAsync(sameTime, count, null, $"Samtidig {count}")));

        var all = await database.Charging.GetFacilitySetupsAsync();
        Assert.Equal(9, all.Count);
        Assert.Equal(all.Count, all.Select(setup => setup.Id).Distinct().Count());
        var overview = await database.Charging.GetFacilityOverviewAsync();
        var expected = all.Where(setup => setup.ValidFrom == sameTime).MaxBy(setup => setup.Id)!;
        Assert.Equal(expected.Id, overview.CurrentSetup!.Id);
        Assert.Equal(expected.Id, FacilitySetupHistory.EffectiveAt(all, ChargingSetup.At(1))!.Id);
        Assert.Single(overview.History, row => row.IsCurrent);
        Assert.Equal(7, overview.History.Count(row => row.IsSuperseded));
        Assert.Equal(
            all.Where(setup => setup.ValidFrom == sameTime).Select(setup => setup.Id).OrderByDescending(id => id),
            overview.History.Where(row => row.Setup.ValidFrom == sameTime).Select(row => row.Setup.Id));
    }

    [Fact]
    public async Task StatementsAtDifferentTimesRegisteredAtTheSameTime_KeepTheOrderOfTheirValidityTimes()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, chargerCount: 1, statedCount: 1);

        await Task.WhenAll(
            database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(3), 2, null, "Eldre"),
            database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(1), 4, null, "Nyere"),
            database.Charging.RegisterFacilitySetupAsync(ChargingSetup.At(2), 3, null, "Midt i mellom"));

        var all = await database.Charging.GetFacilitySetupsAsync();
        Assert.Equal(2, FacilitySetupHistory.EffectiveAt(all, ChargingSetup.At(3))!.SubMeterCount);
        Assert.Equal(3, FacilitySetupHistory.EffectiveAt(all, ChargingSetup.At(2))!.SubMeterCount);
        Assert.Equal(4, FacilitySetupHistory.EffectiveAt(all, ChargingSetup.At(1))!.SubMeterCount);
        var overview = await database.Charging.GetFacilityOverviewAsync();
        Assert.Equal([4, 3, 2, 1], overview.History.Select(row => row.Setup.SubMeterCount));
        Assert.Equal(4, overview.CurrentSetup!.SubMeterCount);
    }
}
