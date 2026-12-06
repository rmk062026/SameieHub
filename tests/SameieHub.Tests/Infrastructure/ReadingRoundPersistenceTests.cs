using Microsoft.Data.Sqlite;
using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;
using SameieHub.Tests.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Reading rounds in SQLite: the migration, what is stored together, and changes made at the same time (made-up data only).</summary>
public class ReadingRoundPersistenceTests
{
    private const string PreviousMigration = "AddFacilitySetups";

    private static async Task<SqliteTestDatabase> CreateDatabaseBeforeTheMigrationAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        await database.ExecuteSqlAsync("PRAGMA journal_mode = WAL");
        await database.MigrateToMigrationAsync(PreviousMigration);

        return database;
    }

    private static Task<string?> ReadingRowsAsync(SqliteTestDatabase database)
    {
        return database.QueryTextAsync(
            "SELECT group_concat(line, char(10)) FROM (SELECT Id || ' ' || PublicId || ' ' || MeterId || ' ' || ReadAt || ' ' || Kwh"
            + " || ' ' || RegisteredAt || ' ' || UpdatedAt || ' ' || ifnull(Notes, '-') || ' ' || ifnull(DeletedAt, '-') AS line FROM MeterReadings ORDER BY Id)");
    }

    private static async Task<ReadingRoundOverview> ReviewAsync(SqliteTestDatabase database, ReadingRound round)
    {
        return (await database.Rounds.GetRoundAsync(round.PublicId))!;
    }

    private static async Task<ReadingRound> ReadEverythingAsync(SqliteTestDatabase database, ChargingSetup setup, ReadingRound round, decimal kwh = 100m)
    {
        await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, kwh * 10, null);
        foreach (var meter in setup.SubMeters)
        {
            await database.Rounds.RegisterReadingAsync(round.Id, meter.Id, kwh, null);
        }

        return (await ReviewAsync(database, round)).Round;
    }

    private static async Task<ReadingRound> CompleteAsync(SqliteTestDatabase database, ChargingSetup setup, ReadingRound round)
    {
        round = await ReadEverythingAsync(database, setup, round);
        await database.Rounds.MarkCheckedAsync(round.Id, round.Revision);
        round = (await ReviewAsync(database, round)).Round;
        await database.Rounds.CompleteAsync(round.Id, round.Revision);

        return (await ReviewAsync(database, round)).Round;
    }

    private static async Task<ReadingRoundProblem?> ProblemOfAsync(Func<Task> action)
    {
        try
        {
            await action();

            return null;
        }
        catch (ReadingRoundException exception)
        {
            return exception.Problem;
        }
    }

    // The migration

    [Fact]
    public async Task UpgradingFromTheSetupMigration_KeepsEveryReadingAndPublicId_AndAddsNoRounds()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        var readingsBefore = await ReadingRowsAsync(database);
        var metersBefore = await database.QueryTextAsync("SELECT group_concat(Id || ' ' || PublicId, char(10)) FROM Meters");

        await database.UpgradeAsync();

        Assert.Equal(readingsBefore, await ReadingRowsAsync(database));
        Assert.Equal(metersBefore, await database.QueryTextAsync("SELECT group_concat(Id || ' ' || PublicId, char(10)) FROM Meters"));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRounds"));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings"));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundMeters"));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(database.DatabasePath));
        Assert.Empty(await database.Rounds.GetRoundsAsync());
    }

    [Fact]
    public async Task AfterTheUpgrade_ReadingsFromBeforeAreOnlyLinkedOnRequest_AndSurviveACancelledRoundUnchanged()
    {
        await using var database = await CreateDatabaseBeforeTheMigrationAsync();
        var readingsBefore = await ReadingRowsAsync(database);
        var firstReadAt = await database.QueryTextAsync("SELECT ReadAt FROM MeterReadings ORDER BY ReadAt, Id LIMIT 1");
        var onThatTime = await database.QueryTextAsync(
            "SELECT group_concat(Id || ' ' || PublicId, char(10)) FROM (SELECT * FROM MeterReadings WHERE ReadAt = '" + firstReadAt + "' ORDER BY Id)");
        await database.UpgradeAsync();
        var readAt = DateTime.SpecifyKind(DateTime.Parse(firstReadAt!), DateTimeKind.Utc);

        var round = await database.Rounds.CreateRoundAsync(readAt, null);

        var overview = await ReviewAsync(database, round);
        Assert.Equal(0, overview.ReadCount);
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings"));
        Assert.Equal(readingsBefore, await ReadingRowsAsync(database));
        var offered = string.Join("\n", overview.LinkableReadings.OrderBy(reading => reading.Id).Select(reading => $"{reading.Id} {reading.PublicId}"));
        Assert.Equal(onThatTime!.Replace("\r", ""), offered, ignoreCase: true);

        foreach (var reading in overview.LinkableReadings)
        {
            await database.Rounds.LinkReadingAsync(round.Id, reading.Id);
        }

        overview = await ReviewAsync(database, round);
        Assert.Equal(overview.LinkableReadings.Count + overview.ReadCount, overview.ReadCount);
        Assert.Equal(readingsBefore, await ReadingRowsAsync(database));

        await database.Rounds.CancelAsync(round.Id, overview.Round.Revision, "Prøvde en runde");

        Assert.Equal(readingsBefore, await ReadingRowsAsync(database));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadingRevisions"));
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
    }

    [Fact]
    public async Task ARoundCanBeSavedHalfFilled_AndContinuedAfterARestart()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 5, 5);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 1000m, null);
        await database.Rounds.RegisterReadingAsync(round.Id, setup.SubMeters[0].Id, 0m, null);

        await database.RestartAsync();

        var overview = (await database.Rounds.GetRoundAsync(round.PublicId))!;
        Assert.Equal((ReadingRoundStatus.Draft, 2, 4), (overview.Round.Status, overview.ReadCount, overview.MissingCount));
        Assert.Equal(0m, overview.Lines.Single(line => line.Meter.Id == setup.SubMeters[0].Id).Reading!.Kwh);
        await database.Rounds.RegisterReadingAsync(round.Id, setup.SubMeters[1].Id, 50m, null);
        Assert.Equal(3, (await ReviewAsync(database, round)).ReadCount);
    }

    [Fact]
    public async Task AReplacementInThePeriod_IsHandledPerPhysicalMeter()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var old = setup.SubMeters[1];
        await database.Charging.RegisterReadingAsync(old.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(30), Kwh = 8000m });
        var replacement = await database.MeterRegister.ReplaceMeterAsync(old.Id, InMemoryMeterRegister.Details(ChargingSetup.At(10), 8100m, 0m));
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);

        var overview = await ReviewAsync(database, round);
        Assert.Equal(4, overview.ExpectedCount);
        Assert.DoesNotContain(overview.Lines, line => line.Meter.Id == old.Id);
        await database.Rounds.RegisterReadingAsync(round.Id, replacement.NewMeterId, 15m, null);

        Assert.Equal([8000m, 8100m], (await database.Charging.GetReadingsAsync(old.Id)).Select(reading => reading.Kwh));
        Assert.Equal([0m, 15m], (await database.Charging.GetReadingsAsync(replacement.NewMeterId)).Select(reading => reading.Kwh));
    }

    // Changes at the same time (two tabs)

    [Fact]
    public async Task TheSameMeterRegisteredByManyTabsAtOnce_IsStoredOnce()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(number =>
            ProblemOfAsync(() => database.Rounds.RegisterReadingAsync(round.Id, setup.SubMeters[0].Id, 10m + number, null))));

        Assert.Single(results, problem => problem == null);
        Assert.All(results.Where(problem => problem != null), problem => Assert.Equal(ReadingRoundProblem.AlreadyRegistered, problem));
        Assert.Single(await database.Charging.GetReadingsAsync(setup.SubMeters[0].Id));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings"));
    }

    [Fact]
    public async Task DifferentMetersRegisteredByManyTabsAtOnce_AreAllStoredAndLinked()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 8, 8);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);

        await Task.WhenAll(setup.SubMeters.Select(meter => database.Rounds.RegisterReadingAsync(round.Id, meter.Id, 10m, null)));

        var overview = await ReviewAsync(database, round);
        Assert.Equal((8, 1), (overview.ReadCount, overview.MissingCount));
        Assert.Equal("8", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings"));
        Assert.True(overview.Round.Revision >= 9);
    }

    [Fact]
    public async Task TwoRoundsOpenedAtOnce_GiveOneRound()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await ChargingSetup.CreateAsync(database, 2, 2);

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Rounds.CreateRoundAsync(ChargingSetup.At(4), null)),
            ProblemOfAsync(() => database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null)),
            ProblemOfAsync(() => database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null)));

        Assert.Single(results, problem => problem == null);
        Assert.All(results.Where(problem => problem != null), problem => Assert.Equal(ReadingRoundProblem.AnotherRoundIsOpen, problem));
        Assert.Single(await database.Rounds.GetRoundsAsync());
    }

    [Fact]
    public async Task CompletingInTwoTabsAtOnce_CompletesOnce()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await ReadEverythingAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        await database.Rounds.MarkCheckedAsync(round.Id, round.Revision);
        round = (await ReviewAsync(database, round)).Round;

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ProblemOfAsync(() => database.Rounds.CompleteAsync(round.Id, round.Revision))));

        Assert.Single(results, problem => problem == null);
        Assert.All(results.Where(problem => problem != null), problem => Assert.Contains(problem, new ReadingRoundProblem?[]
            { ReadingRoundProblem.RoundCompleted, ReadingRoundProblem.ChangedInTheMeantime }));
        var stored = (await ReviewAsync(database, round)).Round;
        Assert.Equal((ReadingRoundStatus.Completed, round.Revision + 1), (stored.Status, stored.Revision));
    }

    [Fact]
    public async Task CompletingAndCancellingAtOnce_LeavesExactlyOneOfThemAndAWholeRound()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await ReadEverythingAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        await database.Rounds.MarkCheckedAsync(round.Id, round.Revision);
        round = (await ReviewAsync(database, round)).Round;

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Rounds.CompleteAsync(round.Id, round.Revision)),
            ProblemOfAsync(() => database.Rounds.CancelAsync(round.Id, round.Revision, "Avbrutt samtidig")));

        Assert.Single(results, problem => problem == null);
        var overview = await ReviewAsync(database, round);
        var activeReadings = (await database.Charging.GetAllReadingsAsync()).Count;
        if (overview.Round.Status == ReadingRoundStatus.Completed)
        {
            Assert.Equal((4, 0), (activeReadings, overview.MissingCount));
        }
        else
        {
            Assert.Equal(ReadingRoundStatus.Cancelled, overview.Round.Status);
            Assert.Equal(0, activeReadings);
            Assert.Equal("4", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadingRevisions WHERE Reason LIKE 'Runde avbrutt:%'"));
        }
    }

    [Fact]
    public async Task ARegistrationAndACancellationAtOnce_LeaveOneOutcomeAndNoReadingInACancelledRound()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 1000m, null);
        round = (await ReviewAsync(database, round)).Round;

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Rounds.CancelAsync(round.Id, round.Revision, "Avbrutt")),
            ProblemOfAsync(() => database.Rounds.RegisterReadingAsync(round.Id, setup.SubMeters[0].Id, 10m, null)));

        var overview = await ReviewAsync(database, round);
        if (results[0] == null)
        {
            Assert.Equal((ReadingRoundStatus.Cancelled, ReadingRoundProblem.RoundCancelled), (overview.Round.Status, results[1]));
        }
        else
        {
            Assert.Equal((ReadingRoundStatus.Draft, ReadingRoundProblem.ChangedInTheMeantime, (ReadingRoundProblem?)null), (overview.Round.Status, results[0], results[1]));
        }

        var activeInACancelledRound = await database.QueryTextAsync(
            "SELECT COUNT(*) FROM MeterReadings WHERE DeletedAt IS NULL AND Id IN "
            + "(SELECT ReadingId FROM ReadingRoundReadings WHERE Origin = 'CreatedByRound' AND ReadingRoundId IN (SELECT Id FROM ReadingRounds WHERE Status = 'Cancelled'))");
        Assert.Equal("0", activeInACancelledRound);
    }

    // Corrections

    [Fact]
    public async Task ACorrectionAfterCompletion_KeepsTheRoundCompletedAndTheHistoryOfTheReading()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await CompleteAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        var reading = (await ReviewAsync(database, round)).Lines.Single(line => line.Meter.Id == setup.SubMeters[0].Id).Reading!;
        database.Clock.Advance(TimeSpan.FromMinutes(5));

        var changed = await database.Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt, Kwh = 101m }, "Lest feil");

        Assert.True(changed);
        var overview = await ReviewAsync(database, round);
        Assert.Equal((ReadingRoundStatus.Completed, round.Revision + 1, 1), (overview.Round.Status, overview.Round.Revision, overview.ChangesAfterwards));
        var line = overview.Lines.Single(existing => existing.Meter.Id == setup.SubMeters[0].Id);
        Assert.Equal((reading.Id, reading.PublicId, 101m, 1, ReadingRoundLineState.Read), (line.Reading!.Id, line.Reading.PublicId, line.Reading.Kwh, line.CorrectionCount, line.State));
        var revision = Assert.Single((await database.Charging.GetReadingHistoryAsync(setup.SubMeters[0].Id)).Single().Revisions);
        Assert.Equal((100m, "Lest feil"), (revision.Kwh, revision.Reason));
    }

    [Fact]
    public async Task ADeletionAfterCompletion_ShowsOnTheRoundAndNeverReopensIt()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await CompleteAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        var reading = (await ReviewAsync(database, round)).Lines.Single(line => line.Meter.Id == setup.SubMeters[1].Id).Reading!;
        database.Clock.Advance(TimeSpan.FromMinutes(5));

        await database.Charging.DeleteReadingAsync(reading.Id, "Lest på feil måler");

        var overview = await ReviewAsync(database, round);
        var line = overview.Lines.Single(existing => existing.Meter.Id == setup.SubMeters[1].Id);
        Assert.Equal(ReadingRoundStatus.Completed, overview.Round.Status);
        Assert.Equal((ReadingRoundLineState.DeletedAfterwards, reading.Id, 1), (line.State, line.Reading!.Id, overview.ChangesAfterwards));
        Assert.Equal(1, overview.MissingCount);
        Assert.False(overview.CanComplete);
    }

    [Fact]
    public async Task ACorrectionInADraft_TakesTheCheckAway_AndTheRoundMustBeCheckedAgain()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await ReadEverythingAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        await database.Rounds.MarkCheckedAsync(round.Id, round.Revision);
        var overview = await ReviewAsync(database, round);
        Assert.True(overview.CanComplete);
        var reading = overview.Lines.Single(line => line.Meter.Id == setup.SubMeters[0].Id).Reading!;

        await database.Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt, Kwh = 105m }, "Lest feil");

        overview = await ReviewAsync(database, round);
        Assert.Null(overview.Round.CheckedAt);
        Assert.Equal([ReadingRoundProblem.NotChecked], overview.Blockers);
        Assert.Equal(ReadingRoundProblem.ChangedInTheMeantime, await ProblemOfAsync(() => database.Rounds.CompleteAsync(round.Id, overview.Round.Revision - 1)));
    }

    [Fact]
    public async Task ADeletionInADraft_MakesTheLineMissingAgain_NeverZero()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await ReadEverythingAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        var reading = (await ReviewAsync(database, round)).Lines.Single(line => line.Meter.Id == setup.SubMeters[2].Id).Reading!;

        await database.Charging.DeleteReadingAsync(reading.Id, "Usikker");

        var line = (await ReviewAsync(database, round)).Lines.Single(existing => existing.Meter.Id == setup.SubMeters[2].Id);
        Assert.Equal((ReadingRoundLineState.Missing, null), (line.State, line.Reading));
    }

    [Fact]
    public async Task TheTimeOfAReadingInARound_CannotBeCorrected()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await ReadEverythingAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        var reading = (await ReviewAsync(database, round)).Lines.Single(line => line.Meter.Id == setup.SubMeters[0].Id).Reading!;
        var before = (await ReviewAsync(database, round)).Round.Revision;

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => database.Charging.CorrectReadingAsync(
            reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt.AddMinutes(5), Kwh = 100m }, "Feil tid"));

        Assert.Equal("ReadAt", exception.ParamName);
        var stored = (await database.Charging.GetReadingsAsync(setup.SubMeters[0].Id)).Single();
        Assert.Equal((reading.ReadAt, 100m, before), (stored.ReadAt, stored.Kwh, (await ReviewAsync(database, round)).Round.Revision));
        Assert.Empty(await database.Charging.GetReadingHistoryAsync(setup.SubMeters[0].Id));
    }

    [Fact]
    public async Task AReadingOfACancelledRound_CannotBeRestored()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        var reading = await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 1000m, null);
        await database.Rounds.CancelAsync(round.Id, (await ReviewAsync(database, round)).Round.Revision, "Feil dato");

        var problem = await ProblemOfAsync(() => database.Charging.RestoreReadingAsync(reading.Id, "Likevel riktig"));

        Assert.Equal(ReadingRoundProblem.RoundCancelled, problem);
        Assert.Empty(await database.Charging.GetAllReadingsAsync());
    }

    [Fact]
    public async Task ReadingsOutsideAnyRound_AreCorrectedAsBefore()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var reading = await database.Charging.RegisterReadingAsync(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(5), Kwh = 10m });

        var changed = await database.Charging.CorrectReadingAsync(
            reading.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(5).AddMinutes(3), Kwh = 11m }, "Rettet");

        Assert.True(changed);
        Assert.Equal(11m, (await database.Charging.GetReadingsAsync(setup.MainMeter.Id)).Single().Kwh);
    }

    // What the database holds by itself

    [Fact]
    public async Task APlanThatFailsHalfway_StoresNothing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        var existing = await database.Charging.RegisterReadingAsync(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(3), Kwh = 1000m });
        var revision = round.Revision;

        var problem = await ProblemOfAsync(() => database.RoundRepository.SaveAsync(register =>
        {
            var stored = register.RoundWithId(round.Id);
            stored.MarkChecked(ChargingSetup.Now);

            // A plan that breaks a rule by itself: a second reading of the same meter at the same time.
            var duplicate = new MeterReading(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = existing.ReadAt, Kwh = 1001m }, ChargingSetup.Now);

            return new ReadingRoundPlan { Round = stored, Now = ChargingSetup.Now, NewReading = duplicate };
        }));

        Assert.Equal(ReadingRoundProblem.ReadingExistsOutsideTheRound, problem);
        var after = await ReviewAsync(database, round);
        Assert.Equal((revision, null), (after.Round.Revision, after.Round.CheckedAt));
        Assert.Single(await database.Charging.GetReadingsAsync(setup.MainMeter.Id));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings"));
    }

    [Fact]
    public async Task TheDatabaseItselfRefusesASecondOpenRoundAndTwoLinksOfOneReading()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        var reading = await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 1000m, null);

        await Assert.ThrowsAsync<SqliteException>(() => database.ExecuteSqlAsync(
            "INSERT INTO ReadingRounds (PublicId, ChargingFacilityId, ReadAt, Status, CreatedAt, Revision) "
            + "VALUES ('11111111-1111-1111-1111-111111111111', 1, '2026-11-01 08:00:00', 'Draft', '2026-11-18 10:00:00', 1)"));
        await Assert.ThrowsAsync<SqliteException>(() => database.ExecuteSqlAsync(
            $"INSERT INTO ReadingRoundReadings (ReadingRoundId, ReadingId, LinkedAt) VALUES ({round.Id}, {reading.Id}, '2026-11-18 10:00:00')"));
    }

    [Fact]
    public async Task AReadingInARound_CanNeverBeRemovedFromTheDatabase()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        var reading = await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 1000m, null);

        await Assert.ThrowsAsync<SqliteException>(() => database.ExecuteSqlAsync($"PRAGMA foreign_keys = ON; DELETE FROM MeterReadings WHERE Id = {reading.Id}"));
        await Assert.ThrowsAsync<SqliteException>(() => database.ExecuteSqlAsync($"PRAGMA foreign_keys = ON; DELETE FROM ReadingRounds WHERE Id = {round.Id}"));

        Assert.Single(await database.Charging.GetReadingsAsync(setup.MainMeter.Id));
    }

    // Readings that existed before the round, cancelling and corrections

    private static async Task<(ChargingSetup Setup, ReadingRound Round, MeterReading Independent)> DraftWithALinkedReadingAsync(SqliteTestDatabase database)
    {
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var independent = await database.Charging.RegisterReadingAsync(
            setup.SubMeters[0].Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(3), Kwh = 40m, Notes = "Opprinnelig" });
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        await database.Rounds.LinkReadingAsync(round.Id, independent.Id);

        return (setup, (await ReviewAsync(database, round)).Round, independent);
    }

    [Fact]
    public async Task CreatingARound_LinksNothingOnItsOwn()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var independent = await database.Charging.RegisterReadingAsync(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(3), Kwh = 900m });

        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);

        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings"));
        Assert.Equal(independent.Id, Assert.Single((await ReviewAsync(database, round)).LinkableReadings).Id);
    }

    [Fact]
    public async Task CancellingARound_ReleasesALinkedReadingAndDeletesOnlyWhatTheRoundRegistered()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (setup, round, independent) = await DraftWithALinkedReadingAsync(database);
        var created = await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 900m, null);
        round = (await ReviewAsync(database, round)).Round;

        await database.Rounds.CancelAsync(round.Id, round.Revision, "Feil runde");

        var stored = (await database.Charging.GetAllReadingsAsync()).Single();
        Assert.Equal((independent.Id, independent.PublicId, 40m, "Opprinnelig"), (stored.Id, stored.PublicId, stored.Kwh, stored.Notes));
        Assert.Empty(await database.Charging.GetReadingHistoryAsync(setup.SubMeters[0].Id));
        Assert.True((await database.Charging.GetReadingHistoryAsync(setup.MainMeter.Id)).Single().Reading.IsDeleted);
        Assert.Equal("1", await database.QueryTextAsync($"SELECT COUNT(*) FROM ReadingRoundReadings WHERE ReadingId = {independent.Id} AND ReleasedAt IS NOT NULL AND Origin = 'LinkedLater'"));
        Assert.Equal("1", await database.QueryTextAsync($"SELECT COUNT(*) FROM ReadingRoundReadings WHERE ReadingId = {created.Id} AND ReleasedAt IS NULL AND Origin = 'CreatedByRound'"));
        Assert.Equal("ok", await database.QueryTextAsync("PRAGMA integrity_check"));
    }

    [Fact]
    public async Task ACorrectedLinkedReading_KeepsItsCorrectionAndHistoryWhenTheRoundIsCancelled()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (setup, round, independent) = await DraftWithALinkedReadingAsync(database);
        await database.Charging.CorrectReadingAsync(independent.Id, new MeterReadingDetails { ReadAt = independent.ReadAt, Kwh = 41m, Notes = "Opprinnelig" }, "Avlest feil");
        round = (await ReviewAsync(database, round)).Round;

        await database.Rounds.CancelAsync(round.Id, round.Revision, "Feil runde");

        var history = Assert.Single(await database.Charging.GetReadingHistoryAsync(setup.SubMeters[0].Id));
        Assert.Equal((41m, false, 1), (history.Reading.Kwh, history.Reading.IsDeleted, history.Revisions.Count));
        Assert.Equal((MeterReadingChangeKind.Corrected, 40m), (history.Revisions[0].ChangeKind, history.Revisions[0].Kwh));
    }

    [Fact]
    public async Task ACorrectedRoundReading_IsDeletedWithTheRoundAndKeepsEveryRevision()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        var created = await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 900m, null);
        await database.Charging.CorrectReadingAsync(created.Id, new MeterReadingDetails { ReadAt = created.ReadAt, Kwh = 901m }, "Rettet");
        round = (await ReviewAsync(database, round)).Round;

        await database.Rounds.CancelAsync(round.Id, round.Revision, "Feil runde");

        var history = Assert.Single(await database.Charging.GetReadingHistoryAsync(setup.MainMeter.Id));
        Assert.Equal([MeterReadingChangeKind.Corrected, MeterReadingChangeKind.Deleted], history.Revisions.Select(revision => revision.ChangeKind));
        Assert.Equal([900m, 901m], history.Revisions.Select(revision => revision.Kwh));
        Assert.Empty(await database.Charging.GetAllReadingsAsync());
    }

    [Fact]
    public async Task AReleasedReading_IsAnOrdinaryReadingAgainThatCanBeChangedFreely()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (setup, round, independent) = await DraftWithALinkedReadingAsync(database);
        await database.Rounds.CancelAsync(round.Id, round.Revision, "Feil runde");
        var cancelled = await ReviewAsync(database, round);

        var changed = await database.Charging.CorrectReadingAsync(
            independent.Id, new MeterReadingDetails { ReadAt = independent.ReadAt.AddMinutes(5), Kwh = 42m, Notes = "Opprinnelig" }, "Ny tid");

        Assert.True(changed);
        Assert.Equal(42m, (await database.Charging.GetReadingsAsync(setup.SubMeters[0].Id)).Single().Kwh);
        Assert.Equal(cancelled.Round.Revision, (await ReviewAsync(database, round)).Round.Revision);
    }

    [Fact]
    public async Task CancellingTwiceAtOnce_CancelsOnceAndDeletesEachReadingOnce()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (setup, round, independent) = await DraftWithALinkedReadingAsync(database);
        await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 900m, null);
        round = (await ReviewAsync(database, round)).Round;

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Rounds.CancelAsync(round.Id, round.Revision, "Første")),
            ProblemOfAsync(() => database.Rounds.CancelAsync(round.Id, round.Revision, "Andre")));

        Assert.Single(results, problem => problem == null);
        Assert.Single(results, problem => problem is ReadingRoundProblem.RoundCancelled or ReadingRoundProblem.ChangedInTheMeantime);
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadingRevisions WHERE Reason LIKE 'Runde avbrutt:%'"));
        Assert.Equal(independent.Id, (await database.Charging.GetAllReadingsAsync()).Single().Id);
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM ReadingRoundReadings WHERE ReleasedAt IS NOT NULL"));
    }

    [Fact]
    public async Task LinkingAndCancellingAtOnce_NeverLeavesAnActiveLinkInACancelledRound()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var independent = await database.Charging.RegisterReadingAsync(setup.MainMeter.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(3), Kwh = 900m });
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        round = (await ReviewAsync(database, round)).Round;

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Rounds.CancelAsync(round.Id, round.Revision, "Avbrutt")),
            ProblemOfAsync(() => database.Rounds.LinkReadingAsync(round.Id, independent.Id)));

        if (results[0] != null)
        {
            // The link came first and moved the number on, so the page that asked to cancel was out of date. It asks again.
            Assert.Equal(ReadingRoundProblem.ChangedInTheMeantime, results[0]);
            var fresh = (await ReviewAsync(database, round)).Round;
            await database.Rounds.CancelAsync(fresh.Id, fresh.Revision, "Avbrutt");
        }

        Assert.Equal(ReadingRoundStatus.Cancelled, (await ReviewAsync(database, round)).Round.Status);
        Assert.Equal("0", await database.QueryTextAsync(
            "SELECT COUNT(*) FROM ReadingRoundReadings WHERE ReleasedAt IS NULL AND ReadingRoundId IN (SELECT Id FROM ReadingRounds WHERE Status = 'Cancelled')"));
        var stored = (await database.Charging.GetAllReadingsAsync()).Single();
        Assert.Equal((independent.Id, 900m), (stored.Id, stored.Kwh));
        Assert.True(results[1] is null or ReadingRoundProblem.RoundCancelled);
    }

    // A round with stale or wrong data cannot be completed

    private static async Task<ReadingRound> CheckedRoundAsync(SqliteTestDatabase database, ChargingSetup setup)
    {
        var round = await ReadEverythingAsync(database, setup, await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null));
        await database.Rounds.MarkCheckedAsync(round.Id, round.Revision);

        return (await ReviewAsync(database, round)).Round;
    }

    [Fact]
    public async Task ACorrectionInAnotherTabAfterTheCheck_StopsACompletionFromAStalePage()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var seen = await CheckedRoundAsync(database, setup);
        var reading = (await database.Charging.GetReadingsAsync(setup.SubMeters[0].Id)).Single();
        await database.Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt, Kwh = 101m }, "Rettet i en annen fane");

        Assert.Equal(ReadingRoundProblem.ChangedInTheMeantime, await ProblemOfAsync(() => database.Rounds.CompleteAsync(seen.Id, seen.Revision)));
        var fresh = await ReviewAsync(database, seen);
        Assert.Equal(ReadingRoundProblem.NotChecked, await ProblemOfAsync(() => database.Rounds.CompleteAsync(fresh.Round.Id, fresh.Round.Revision)));
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(database, seen)).Round.Status);
    }

    [Fact]
    public async Task ADeletionInAnotherTabAfterTheCheck_StopsACompletion()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var seen = await CheckedRoundAsync(database, setup);
        var reading = (await database.Charging.GetReadingsAsync(setup.SubMeters[1].Id)).Single();
        await database.Charging.DeleteReadingAsync(reading.Id, "Slettet i en annen fane");

        var fresh = await ReviewAsync(database, seen);

        Assert.Equal(ReadingRoundProblem.ChangedInTheMeantime, await ProblemOfAsync(() => database.Rounds.CompleteAsync(seen.Id, seen.Revision)));
        Assert.Equal(ReadingRoundProblem.NotAllRead, await ProblemOfAsync(() => database.Rounds.CompleteAsync(fresh.Round.Id, fresh.Round.Revision)));
    }

    [Fact]
    public async Task ASubMeterStatementThatNoLongerMatches_StopsACompletionEvenWhenTheRoundWasChecked()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 2, 2);
        var seen = await CheckedRoundAsync(database, setup);
        await database.ExecuteSqlAsync("UPDATE FacilitySetups SET SubMeterCount = 3");

        Assert.Equal(ReadingRoundProblem.SetupMismatch, await ProblemOfAsync(() => database.Rounds.CompleteAsync(seen.Id, seen.Revision)));
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(database, seen)).Round.Status);
    }
}
