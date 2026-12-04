using Microsoft.Data.Sqlite;
using SameieHub.Domain;
using static SameieHub.Tests.Infrastructure.ChargingSetup;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Correction history, logical deletion, public ids and precision against a real temporary SQLite database.</summary>
public class MeterReadingHistoryPersistenceTests : IAsyncLifetime
{
    private SqliteTestDatabase _database = null!;
    private ChargingSetup _setup = null!;

    private int MeterId => _setup.MainMeter.Id;

    public async Task InitializeAsync()
    {
        _database = await SqliteTestDatabase.CreateAsync();
        _setup = await ChargingSetup.CreateAsync(_database, chargerCount: 1);
    }

    public async Task DisposeAsync()
    {
        await _database.DisposeAsync();
    }

    private Task<MeterReading> RegisterAsync(int daysAgo, decimal kwh, string? notes = null)
    {
        return _database.Charging.RegisterReadingAsync(MeterId, new MeterReadingDetails { ReadAt = At(daysAgo).AddSeconds(37.5), Kwh = kwh, Notes = notes });
    }

    [Theory]
    [InlineData("0.000001")]
    [InlineData("1234.567891")]
    [InlineData("9999999.999999")]
    public async Task SixDecimals_AreStoredAsExactText(string text)
    {
        var kwh = decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        var reading = await RegisterAsync(10, kwh);
        await _database.RestartAsync();

        Assert.Equal(kwh, (await _database.Charging.GetReadingsAsync(MeterId)).Single().Kwh);
        Assert.Equal(text, await _database.QueryTextAsync($"SELECT Kwh FROM MeterReadings WHERE Id = {reading.Id}"));
    }

    [Fact]
    public async Task PublicIds_AreStoredAndStayTheSameAfterRestartAndCorrection()
    {
        var reading = await RegisterAsync(10, 100m);
        var meterId = _setup.MainMeter.PublicId;

        await _database.Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt, Kwh = 101m }, "Rettet");
        await _database.RestartAsync();

        var stored = (await _database.Charging.GetReadingsAsync(MeterId)).Single();
        Assert.Equal(reading.PublicId, stored.PublicId);
        Assert.Equal(meterId, (await _database.Charging.GetMainMeterAsync())!.PublicId);
        Assert.Equal(
            reading.PublicId.ToString().ToUpperInvariant(),
            await _database.QueryTextAsync($"SELECT PublicId FROM MeterReadings WHERE Id = {reading.Id}"));
    }

    [Fact]
    public async Task TwoReadingsOrMeters_CannotShareAPublicId()
    {
        var first = await RegisterAsync(20, 100m);
        var second = await RegisterAsync(10, 200m);

        await Assert.ThrowsAsync<SqliteException>(() => _database.ExecuteSqlAsync(
            $"UPDATE MeterReadings SET PublicId = (SELECT PublicId FROM MeterReadings WHERE Id = {first.Id}) WHERE Id = {second.Id}"));
        await Assert.ThrowsAsync<SqliteException>(() => _database.ExecuteSqlAsync(
            $"UPDATE Meters SET PublicId = (SELECT PublicId FROM Meters WHERE Id = {MeterId}) WHERE Id <> {MeterId}"));
    }

    [Fact]
    public async Task CorrectionDeletionAndRestore_AreKeptWithTheEarlierValuesAfterRestart()
    {
        var reading = await RegisterAsync(10, 100.000001m, "Opprinnelig");

        await _database.Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt, Kwh = 105.5m }, "Rettet verdi");
        await _database.Charging.DeleteReadingAsync(reading.Id, "Feil måler");
        await _database.Charging.RestoreReadingAsync(reading.Id, "Riktig måler likevel");
        await _database.RestartAsync();

        var history = (await _database.Charging.GetReadingHistoryAsync(MeterId)).Single();
        Assert.Equal([1, 2, 3], history.Revisions.Select(revision => revision.RevisionNumber));
        Assert.Equal([100.000001m, 105.5m, 105.5m], history.Revisions.Select(revision => revision.Kwh));
        Assert.Equal("Opprinnelig", history.Revisions[0].Notes);
        Assert.Equal(reading.ReadAt, history.Revisions[0].ReadAt);
        Assert.Equal(DateTimeKind.Utc, history.Revisions[0].ReadAt.Kind);
        Assert.Equal(["Rettet verdi", "Feil måler", "Riktig måler likevel"], history.Revisions.Select(revision => revision.Reason));
        Assert.Equal(reading.ReadAt, history.Reading.ReadAt);
    }

    [Fact]
    public async Task ADeletedReading_StaysInTheDatabaseAndOutOfTheCalculations()
    {
        await RegisterAsync(30, 1000m);
        var wrong = await RegisterAsync(20, 1100m);
        await RegisterAsync(10, 1200m);

        await _database.Charging.DeleteReadingAsync(wrong.Id, "Feil verdi");
        await _database.RestartAsync();

        Assert.Equal([1000m, 1200m], (await _database.Charging.GetReadingsAsync(MeterId)).Select(reading => reading.Kwh));
        Assert.Equal(2, (await _database.Charging.GetAllReadingsAsync()).Count);
        Assert.Equal("3", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadings"));
        Assert.True((await _database.Charging.GetReadingHistoryAsync(MeterId)).Single().Reading.IsDeleted);
    }

    [Fact]
    public async Task ANewReading_CanTakeTheTimeOfADeletedOne_ButTwoActiveOnesCannotShareIt()
    {
        var wrong = await RegisterAsync(10, 9000m);
        await _database.Charging.DeleteReadingAsync(wrong.Id, "Feil verdi");

        await RegisterAsync(10, 900m);

        await Assert.ThrowsAsync<ArgumentException>(
            () => _database.ReadingRepository.AddAsync(new MeterReading(MeterId, new MeterReadingDetails { ReadAt = wrong.ReadAt, Kwh = 901m }, Now)));
        Assert.Equal("2", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadings"));
    }

    [Fact]
    public async Task AReadingWithHistory_CannotBeRemovedFromTheDatabase()
    {
        var reading = await RegisterAsync(10, 100m);
        await _database.Charging.DeleteReadingAsync(reading.Id, "Feil");

        await Assert.ThrowsAsync<SqliteException>(
            () => _database.ExecuteSqlAsync($"PRAGMA foreign_keys = ON; DELETE FROM MeterReadings WHERE Id = {reading.Id}"));

        Assert.Equal("1", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadings"));
    }

    [Fact]
    public async Task WhenTheRevisionCannotBeStored_TheReadingIsNotChanged()
    {
        var reading = await RegisterAsync(10, 100m);
        await _database.ExecuteSqlAsync(
            "CREATE TRIGGER FailRevision BEFORE INSERT ON MeterReadingRevisions BEGIN SELECT RAISE(ABORT, 'simulated failure'); END");

        await Assert.ThrowsAnyAsync<Exception>(
            () => _database.Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = reading.ReadAt, Kwh = 200m }, "Rettet"));
        await Assert.ThrowsAnyAsync<Exception>(() => _database.Charging.DeleteReadingAsync(reading.Id, "Feil"));

        var stored = (await _database.Charging.GetReadingsAsync(MeterId)).Single();
        Assert.Equal(100m, stored.Kwh);
        Assert.Null(stored.DeletedAt);
    }

    [Theory]
    [InlineData("INSERT ON MeterReadingRevisions")]
    [InlineData("UPDATE ON MeterReadings")]
    public async Task WhenEitherRowCannotBeStored_NoKindOfChangeLeavesAnythingBehind(string failingStep)
    {
        var active = await RegisterAsync(20, 100m);
        var deleted = await RegisterAsync(10, 200m);
        await _database.Charging.DeleteReadingAsync(deleted.Id, "Feil");
        const string everything = "SELECT (SELECT group_concat(Id || ' ' || ReadAt || ' ' || Kwh || ' ' || UpdatedAt || ' ' || ifnull(DeletedAt, '-')) FROM MeterReadings)"
            + " || ' / ' || (SELECT group_concat(ReadingId || ' ' || RevisionNumber || ' ' || ChangeKind) FROM MeterReadingRevisions)";
        var before = await _database.QueryTextAsync(everything);
        await _database.ExecuteSqlAsync($"CREATE TRIGGER FailStep BEFORE {failingStep} BEGIN SELECT RAISE(ABORT, 'simulated failure'); END");

        await Assert.ThrowsAnyAsync<Exception>(
            () => _database.Charging.CorrectReadingAsync(active.Id, new MeterReadingDetails { ReadAt = active.ReadAt, Kwh = 150m }, "Rettet"));
        await Assert.ThrowsAnyAsync<Exception>(() => _database.Charging.DeleteReadingAsync(active.Id, "Feil"));
        await Assert.ThrowsAnyAsync<Exception>(() => _database.Charging.RestoreReadingAsync(deleted.Id, "Angre"));

        Assert.Equal(before, await _database.QueryTextAsync(everything));

        await _database.ExecuteSqlAsync("DROP TRIGGER FailStep");
        await _database.Charging.RestoreReadingAsync(deleted.Id, "Angre");
        Assert.Equal([1, 2], (await _database.Charging.GetReadingHistoryAsync(MeterId)).Single().Revisions.Select(revision => revision.RevisionNumber));
    }

    // Restoring after new readings have been registered.

    [Theory]
    [InlineData(25, 1150, false)] // registered before the deleted one, higher than it
    [InlineData(15, 1050, false)] // registered after the deleted one, lower than it
    [InlineData(25, 1050, true)]
    [InlineData(15, 1150, true)]
    public async Task Restoring_AfterNewReadingsWereRegistered_OnlyWorksWhenTheOldOneStillFits(int daysAgo, int kwh, bool fits)
    {
        await RegisterAsync(30, 1000m);
        var deleted = await RegisterAsync(20, 1100m);
        await RegisterAsync(10, 1200m);
        await _database.Charging.DeleteReadingAsync(deleted.Id, "Feil");
        await RegisterAsync(daysAgo, kwh);

        if (fits)
        {
            await _database.Charging.RestoreReadingAsync(deleted.Id, "Angre");
        }
        else
        {
            await Assert.ThrowsAsync<MeterReadingSequenceException>(() => _database.Charging.RestoreReadingAsync(deleted.Id, "Angre"));
        }

        await _database.RestartAsync();
        var values = (await _database.Charging.GetReadingsAsync(MeterId)).Select(reading => reading.Kwh).ToList();
        Assert.Equal(values.Order(), values);
        Assert.Equal(fits ? 4 : 3, values.Count);
        Assert.Equal(fits ? 2 : 1, (await _database.Charging.GetReadingHistoryAsync(MeterId)).Single().Revisions.Count);
    }

    [Fact]
    public async Task TwoChangesFromTheSameStartingPoint_TheSecondIsRefusedAndNothingIsOverwritten()
    {
        var reading = await RegisterAsync(10, 100m);
        var first = (await _database.ReadingRepository.GetByIdAsync(reading.Id))!;
        var second = (await _database.ReadingRepository.GetByIdAsync(reading.Id))!;
        var firstRevision = MeterReadingRevision.Capture(first, 1, MeterReadingChangeKind.Corrected, "Første", Now);
        var secondRevision = MeterReadingRevision.Capture(second, 1, MeterReadingChangeKind.Corrected, "Andre", Now);
        first.Correct(new MeterReadingDetails { ReadAt = first.ReadAt, Kwh = 110m }, Now);
        second.Correct(new MeterReadingDetails { ReadAt = second.ReadAt, Kwh = 120m }, Now);

        await _database.ReadingRepository.SaveChangeAsync(first, firstRevision);
        await Assert.ThrowsAsync<MeterReadingChangedException>(() => _database.ReadingRepository.SaveChangeAsync(second, secondRevision));

        Assert.Equal(110m, (await _database.Charging.GetReadingsAsync(MeterId)).Single().Kwh);
        Assert.Equal("1", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadingRevisions"));
    }
}
