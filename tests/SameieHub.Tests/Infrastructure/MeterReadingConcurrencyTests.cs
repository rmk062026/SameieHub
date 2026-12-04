using Microsoft.Data.Sqlite;
using SameieHub.Domain;
using SameieHub.Tests.Fakes;
using static SameieHub.Tests.Infrastructure.ChargingSetup;

namespace SameieHub.Tests.Infrastructure;

/// <summary>
/// Two changes at the same time, for example from two browser tabs, against a real temporary SQLite database. The other
/// change is made at an exact point in the middle of the first one, so each interleaving is the same in every run.
/// </summary>
public class MeterReadingConcurrencyTests : IAsyncLifetime
{
    private SqliteTestDatabase _database = null!;
    private ChargingSetup _setup = null!;

    private int MeterId => _setup.MainMeter.Id;

    private ChargingService Other => _database.Charging;

    public async Task InitializeAsync()
    {
        _database = await SqliteTestDatabase.CreateAsync();
        _setup = await ChargingSetup.CreateAsync(_database, chargerCount: 1);
    }

    public async Task DisposeAsync()
    {
        await _database.DisposeAsync();
    }

    private Task<MeterReading> RegisterAsync(int daysAgo, decimal kwh)
    {
        return Other.RegisterReadingAsync(MeterId, Details(daysAgo, kwh));
    }

    private static MeterReadingDetails Details(int daysAgo, decimal kwh)
    {
        return new MeterReadingDetails { ReadAt = At(daysAgo), Kwh = kwh };
    }

    private (ChargingService Service, InterruptingReadingRepository Repository) CreateInterruptedService()
    {
        var repository = new InterruptingReadingRepository(_database.ReadingRepository);
        var service = new ChargingService(
            _database.FacilityRepository, _database.ChargerRepository, _database.MeterRepository, repository, _database.Repository, _database.Clock);

        return (service, repository);
    }

    private async Task<string> StateAsync()
    {
        var readings = await Other.GetReadingsAsync(MeterId);
        var history = await Other.GetReadingHistoryAsync(MeterId);

        return string.Join(";", readings.Select(reading => $"{reading.Id}={reading.Kwh}"))
            + "|" + string.Join(";", history.SelectMany(entry => entry.Revisions).Select(revision => $"{revision.ReadingId}.{revision.RevisionNumber}:{revision.ChangeKind}:{revision.Kwh}"));
    }

    // The same reading changed twice. The other change is stored after the first one has read the reading.

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Correction_WhenTheReadingIsCorrectedInTheMiddle_IsRefused(bool beforeTheRevisionsAreRead)
    {
        var reading = await RegisterAsync(10, 100m);
        var (service, repository) = CreateInterruptedService();
        var afterOther = string.Empty;
        repository.Interrupt(beforeTheRevisionsAreRead, async () =>
        {
            await Other.CorrectReadingAsync(reading.Id, Details(10, 150m), "Den andre");
            afterOther = await StateAsync();
        });

        await Assert.ThrowsAsync<MeterReadingChangedException>(() => service.CorrectReadingAsync(reading.Id, Details(10, 120m), "Den første"));

        Assert.Equal(afterOther, await StateAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Correction_WhenTheReadingIsDeletedInTheMiddle_DoesNotBringItBack(bool beforeTheRevisionsAreRead)
    {
        var reading = await RegisterAsync(10, 100m);
        var (service, repository) = CreateInterruptedService();
        var afterOther = string.Empty;
        repository.Interrupt(beforeTheRevisionsAreRead, async () =>
        {
            await Other.DeleteReadingAsync(reading.Id, "Den andre");
            afterOther = await StateAsync();
        });

        await Assert.ThrowsAsync<MeterReadingChangedException>(() => service.CorrectReadingAsync(reading.Id, Details(10, 120m), "Den første"));

        Assert.Equal(afterOther, await StateAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deletion_WhenTheReadingIsCorrectedInTheMiddle_KeepsTheCorrection(bool beforeTheRevisionsAreRead)
    {
        var reading = await RegisterAsync(10, 100m);
        var (service, repository) = CreateInterruptedService();
        var afterOther = string.Empty;
        repository.Interrupt(beforeTheRevisionsAreRead, async () =>
        {
            await Other.CorrectReadingAsync(reading.Id, Details(10, 150m), "Den andre");
            afterOther = await StateAsync();
        });

        await Assert.ThrowsAsync<MeterReadingChangedException>(() => service.DeleteReadingAsync(reading.Id, "Den første"));

        Assert.Equal(afterOther, await StateAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restore_WhenTheReadingIsRestoredAndCorrectedInTheMiddle_IsRefused(bool beforeTheRevisionsAreRead)
    {
        var reading = await RegisterAsync(10, 100m);
        await Other.DeleteReadingAsync(reading.Id, "Feil");
        var (service, repository) = CreateInterruptedService();
        var afterOther = string.Empty;
        repository.Interrupt(beforeTheRevisionsAreRead, async () =>
        {
            await Other.RestoreReadingAsync(reading.Id, "Den andre");
            await Other.CorrectReadingAsync(reading.Id, Details(10, 150m), "Den andre");
            afterOther = await StateAsync();
        });

        await Assert.ThrowsAsync<MeterReadingChangedException>(() => service.RestoreReadingAsync(reading.Id, "Den første"));

        Assert.Equal(afterOther, await StateAsync());
    }

    // Different readings of the same meter. Each change is valid on its own, but not together.

    [Fact]
    public async Task Restore_WhenAReadingThatDoesNotFitIsRegisteredInTheMiddle_IsRefused()
    {
        var wrong = await RegisterAsync(20, 1100m);
        await Other.DeleteReadingAsync(wrong.Id, "Feil");
        var (service, repository) = CreateInterruptedService();
        repository.Interrupt(false, () => RegisterAsync(10, 1050m));

        await Assert.ThrowsAsync<MeterReadingSequenceException>(() => service.RestoreReadingAsync(wrong.Id, "Likevel riktig"));

        Assert.Equal([1050m], (await Other.GetReadingsAsync(MeterId)).Select(reading => reading.Kwh));
        Assert.Single((await Other.GetReadingHistoryAsync(MeterId)).Single().Revisions);
    }

    [Fact]
    public async Task Registration_WhenADeletedReadingThatDoesNotFitIsRestoredInTheMiddle_IsRefused()
    {
        var deleted = await RegisterAsync(20, 1100m);
        await Other.DeleteReadingAsync(deleted.Id, "Feil");
        var (service, repository) = CreateInterruptedService();
        repository.InterruptBeforeAdding(() => Other.RestoreReadingAsync(deleted.Id, "Likevel riktig"));

        await Assert.ThrowsAsync<MeterReadingSequenceException>(() => service.RegisterReadingAsync(MeterId, Details(10, 1050m)));

        Assert.Equal([1100m], (await Other.GetReadingsAsync(MeterId)).Select(reading => reading.Kwh));
    }

    [Fact]
    public async Task ReadingSet_WhenOneMeterNoLongerFits_StoresNothingAndNamesTheMeter()
    {
        var subMeterId = _setup.SubMeters[0].Id;
        var (service, repository) = CreateInterruptedService();
        repository.InterruptBeforeAdding(() => Other.RegisterReadingAsync(subMeterId, Details(20, 500m)));

        var exception = await Assert.ThrowsAsync<MeterReadingSequenceException>(() => service.RegisterReadingSetAsync(new MeterReadingSetDetails
        {
            ReadAt = At(10),
            MainMeterKwh = 1000m,
            SubMeterKwh = new Dictionary<int, decimal?> { [subMeterId] = 400m }
        }));

        Assert.Equal(subMeterId, exception.MeterId);
        Assert.Empty(await Other.GetReadingsAsync(MeterId));
    }

    [Fact]
    public async Task Correction_WhenANeighbourIsCorrectedInTheMiddle_CannotPassIt()
    {
        var first = await RegisterAsync(20, 100m);
        var second = await RegisterAsync(10, 200m);
        var (service, repository) = CreateInterruptedService();
        repository.Interrupt(false, () => Other.CorrectReadingAsync(second.Id, Details(10, 120m), "Den andre"));

        await Assert.ThrowsAsync<MeterReadingSequenceException>(() => service.CorrectReadingAsync(first.Id, Details(20, 180m), "Den første"));

        Assert.Equal([100m, 120m], (await Other.GetReadingsAsync(MeterId)).Select(reading => reading.Kwh));
    }

    [Fact]
    public async Task ASave_WaitsForAnotherWriterAndThenChecksWhatThatWriterStored()
    {
        var reading = await RegisterAsync(10, 100m);
        await using var connection = new SqliteConnection($"Data Source={_database.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        await using var otherWriter = connection.BeginTransaction(deferred: false);
        await using var command = connection.CreateCommand();
        command.Transaction = otherWriter;
        command.CommandText = $"UPDATE MeterReadings SET Kwh = '150.0' WHERE Id = {reading.Id}";
        await command.ExecuteNonQueryAsync();

        var (service, repository) = CreateInterruptedService();
        var hasRead = new TaskCompletionSource();
        repository.Interrupt(false, () =>
        {
            hasRead.SetResult();

            return Task.CompletedTask;
        });
        var save = Task.Run(() => service.CorrectReadingAsync(reading.Id, Details(10, 120m), "Venter"));
        await hasRead.Task;
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(save.IsCompleted);
        await otherWriter.CommitAsync();

        await Assert.ThrowsAsync<MeterReadingChangedException>(() => save);
        Assert.Equal(150m, (await Other.GetReadingsAsync(MeterId)).Single().Kwh);
    }

    /// <summary>Real parallel calls, without a chosen interleaving: whatever wins, the history must add up.</summary>
    [Fact]
    public async Task ManyParallelChanges_LeaveAChronologyAndAHistoryThatAddUp()
    {
        var first = await RegisterAsync(30, 100m);
        var middle = await RegisterAsync(20, 200m);
        var last = await RegisterAsync(10, 300m);

        for (var round = 0; round < 5; round++)
        {
            var changes = new Func<Task>[]
            {
                () => Other.CorrectReadingAsync(first.Id, Details(30, 100m + (round * 30)), "A"),
                () => Other.CorrectReadingAsync(middle.Id, Details(20, 110m + (round * 20)), "B"),
                () => Other.CorrectReadingAsync(middle.Id, Details(20, 290m - round), "C"),
                () => Other.DeleteReadingAsync(middle.Id, "D"),
                () => Other.RestoreReadingAsync(middle.Id, "E"),
                () => Other.CorrectReadingAsync(last.Id, Details(10, 250m + round), "F")
            };

            await Task.WhenAll(changes.Select(change => Task.Run(() => IgnoreRefusalAsync(change))));
        }

        var readings = await Other.GetReadingsAsync(MeterId);
        Assert.Equal(readings.Select(reading => reading.Kwh).Order(), readings.Select(reading => reading.Kwh));
        foreach (var entry in await Other.GetReadingHistoryAsync(MeterId))
        {
            Assert.Equal(Enumerable.Range(1, entry.Revisions.Count), entry.Revisions.Select(revision => revision.RevisionNumber));
            var deletions = entry.Revisions.Count(revision => revision.ChangeKind == MeterReadingChangeKind.Deleted);
            var restores = entry.Revisions.Count(revision => revision.ChangeKind == MeterReadingChangeKind.Restored);
            Assert.Equal(entry.Reading.IsDeleted ? 1 : 0, deletions - restores);
        }
    }

    /// <summary>A change that loses to another one is refused with one of the known errors. Anything else fails the test.</summary>
    private static async Task IgnoreRefusalAsync(Func<Task> change)
    {
        try
        {
            await change();
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException)
        {
        }
    }
}
