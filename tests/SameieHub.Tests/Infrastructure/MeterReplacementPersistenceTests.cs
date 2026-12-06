using Microsoft.Data.Sqlite;
using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;
using SameieHub.Tests.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Replacing physical meters against a real SQLite database: what is stored, atomically, also at the same time.</summary>
public class MeterReplacementPersistenceTests : IAsyncLifetime
{
    private static readonly Guid AppId = new("11111111-2222-3333-4444-555555555555");

    /// <summary>Every meter row, reading, revision, replacement and link as one text.</summary>
    private const string Everything =
        "SELECT ifnull((SELECT group_concat(Id || ' ' || ifnull(SerialNumber, '-') || ' ' || ifnull(InstalledAt, '-') || ' ' || ifnull(RetiredAt, '-')) FROM Meters), '')"
        + " || '/' || ifnull((SELECT group_concat(Id || ' ' || MeterId || ' ' || ReadAt || ' ' || Kwh || ' ' || ifnull(DeletedAt, '-')) FROM MeterReadings), '')"
        + " || '/' || ifnull((SELECT group_concat(ReadingId || ' ' || RevisionNumber) FROM MeterReadingRevisions), '')"
        + " || '/' || ifnull((SELECT group_concat(Id || ' ' || ifnull(AnnulledAt, '-')) FROM MeterReplacements), '')"
        + " || '/' || ifnull((SELECT group_concat(Id || ' ' || MeterId || ' ' || ValidFrom || ' ' || ifnull(ValidTo, '-') || ' ' || ifnull(RemovedAt, '-')) FROM MeterExternalIds), '')";

    private SqliteTestDatabase _database = default!;
    private ChargingSetup _setup = default!;

    private Meter Sub => _setup.SubMeters[0];

    private static DateTime Swap => ChargingSetup.At(10);

    public async Task InitializeAsync()
    {
        _database = await SqliteTestDatabase.CreateAsync();
        _setup = await ChargingSetup.CreateAsync(_database);
        await _database.Charging.RegisterReadingSetAsync(_setup.Set(30, 10000m, ChargingSetup.Same(8300m)));
    }

    public async Task DisposeAsync() => await _database.DisposeAsync();

    private Task<MeterReplacement> ReplaceAsync(Meter? meter = null, decimal? oldEnd = 8450m, decimal? newStart = 0m, string? serial = "SN-NY")
    {
        return _database.MeterRegister.ReplaceMeterAsync((meter ?? Sub).Id, InMemoryMeterRegister.Details(Swap, oldEnd, newStart, serial));
    }

    private Task<string?> EverythingAsync() => _database.QueryTextAsync(Everything);

    private async Task AssertTheDatabaseIsSoundAsync()
    {
        Assert.Equal("ok", await _database.QueryTextAsync("PRAGMA integrity_check"));
        Assert.Null(await _database.QueryTextAsync("PRAGMA foreign_key_check"));
        Assert.Empty(DatabaseBackupValidator.FindProblems(_database.DatabasePath));
    }

    [Fact]
    public async Task AReplacement_IsStoredAndReadAfterARestart()
    {
        await _database.MeterRegister.LinkExternalIdAsync(Sub.Id, "Ladeavlesning", AppId, ChargingSetup.At(40));
        var publicId = Sub.PublicId;

        var replacement = await ReplaceAsync();
        await _database.RestartAsync();

        var register = await _database.MeterRegister.GetAsync();
        var old = register.MeterWithId(Sub.Id);
        var added = register.MeterWithId(replacement.NewMeterId);
        Assert.Equal(publicId, old.PublicId);
        Assert.NotEqual(publicId, added.PublicId);
        Assert.Equal(Swap, old.RetiredAt);
        Assert.Equal((Swap, (DateTime?)null, "SN-NY"), (added.InstalledAt!.Value, added.RetiredAt, added.SerialNumber));
        Assert.Equal(DateTimeKind.Utc, added.InstalledAt!.Value.Kind);
        Assert.Equal([8300m, 8450m], register.ReadingsOf(old.Id).Select(reading => reading.Kwh));
        Assert.Equal([0m], register.ReadingsOf(added.Id).Select(reading => reading.Kwh));
        Assert.Equal(register.ReadingsOf(old.Id)[1].Id, register.Replacements.Single().EndReadingId);
        Assert.Equal(register.ReadingsOf(added.Id)[0].Id, register.Replacements.Single().StartReadingId);
        Assert.Equal(Swap, register.LinksOf(old.Id).Single().ValidTo);
        Assert.Equal((AppId, Swap), (register.LinksOf(added.Id).Single().ExternalId, register.LinksOf(added.Id).Single().ValidFrom));
        Assert.Equal(added.Id, (await _database.Charging.GetSubMeterAsync(old.EvChargerId!.Value))!.Id);
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task TheConsumptionAcrossAStoredReplacement_IsTheSumOfBothMeters()
    {
        var replacement = await ReplaceAsync();
        var subs = ChargingSetup.Same(8310m);
        subs[0] = null;
        var set = _setup.Set(1, 10500m, subs);
        var values = new Dictionary<int, decimal?>(set.SubMeterKwh);
        values.Remove(Sub.Id);
        values[replacement.NewMeterId] = 125m;

        var result = await _database.Charging.RegisterReadingSetAsync(set with { SubMeterKwh = values });

        var reconciliation = result.Reconciliation!;
        Assert.True(reconciliation.IsComplete);
        Assert.Equal(8, reconciliation.SubMeters.Count);
        Assert.Equal(275m + 7 * 10m, reconciliation.SubMeterKwh);
        Assert.Equal(500m - 345m, reconciliation.Difference);
    }

    [Theory]
    [InlineData("UPDATE ON Meters")]
    [InlineData("INSERT ON Meters")]
    [InlineData("INSERT ON MeterReadings")]
    [InlineData("INSERT ON MeterReplacements")]
    [InlineData("UPDATE ON MeterExternalIds")]
    [InlineData("INSERT ON MeterExternalIds")]
    public async Task WhenAnyStepOfAReplacementCannotBeStored_NothingIsStored(string failingStep)
    {
        await _database.MeterRegister.LinkExternalIdAsync(Sub.Id, "Ladeavlesning", AppId, ChargingSetup.At(40));
        var before = await EverythingAsync();
        await _database.ExecuteSqlAsync($"CREATE TRIGGER FailStep BEFORE {failingStep} BEGIN SELECT RAISE(ABORT, 'simulated failure'); END");

        await Assert.ThrowsAnyAsync<Exception>(() => ReplaceAsync());

        Assert.Equal(before, await EverythingAsync());
        await _database.ExecuteSqlAsync("DROP TRIGGER FailStep");
        await ReplaceAsync();
        await AssertTheDatabaseIsSoundAsync();
    }

    [Theory]
    [InlineData("UPDATE ON Meters")]
    [InlineData("UPDATE ON MeterReplacements")]
    [InlineData("UPDATE ON MeterReadings")]
    [InlineData("INSERT ON MeterReadingRevisions")]
    [InlineData("UPDATE ON MeterExternalIds")]
    public async Task WhenAnyStepOfAnAnnulmentCannotBeStored_NothingIsChanged(string failingStep)
    {
        await _database.MeterRegister.LinkExternalIdAsync(Sub.Id, "Ladeavlesning", AppId, ChargingSetup.At(40));
        var replacement = await ReplaceAsync();
        var before = await EverythingAsync();
        await _database.ExecuteSqlAsync($"CREATE TRIGGER FailStep BEFORE {failingStep} BEGIN SELECT RAISE(ABORT, 'simulated failure'); END");

        await Assert.ThrowsAnyAsync<Exception>(() => _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil"));

        Assert.Equal(before, await EverythingAsync());
        await _database.ExecuteSqlAsync("DROP TRIGGER FailStep");
        await _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil");
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task AnAnnulment_IsStoredWithHistory_AndTheMeterCanBeReplacedAgain()
    {
        await _database.MeterRegister.LinkExternalIdAsync(Sub.Id, "Ladeavlesning", AppId, ChargingSetup.At(40));
        var first = await ReplaceAsync();

        await _database.MeterRegister.AnnulReplacementAsync(first.Id, "Feil lader");

        var register = await _database.MeterRegister.GetAsync();
        Assert.True(register.MeterWithId(first.NewMeterId).IsAnnulled);
        Assert.True(register.MeterWithId(Sub.Id).IsInService);
        Assert.Null(register.LinksOf(Sub.Id).Single().ValidTo);
        Assert.Equal("3", await _database.QueryTextAsync($"SELECT COUNT(*) FROM MeterReadings WHERE MeterId IN ({Sub.Id}, {first.NewMeterId})"));
        Assert.Equal(2, (await _database.Charging.GetReadingHistoryAsync(Sub.Id)).Count + (await _database.Charging.GetReadingHistoryAsync(first.NewMeterId)).Count);

        // The same serial number and time can be used for the correct replacement.
        await ReplaceAsync();
        Assert.Equal("2", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReplacements"));
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task TwoReplacementsOfTheSameMeterAtTheSameTime_OnlyOneIsStored()
    {
        var attempts = Enumerable.Range(1, 4)
            .Select(number => Task.Run(async () =>
            {
                try
                {
                    await ReplaceAsync(serial: $"SN-{number}");
                    return true;
                }
                catch (MeterRegisterException exception) when (exception.Problem == MeterRegisterProblem.MeterNotInService)
                {
                    return false;
                }
            }))
            .ToList();

        var results = await Task.WhenAll(attempts);

        Assert.Single(results, stored => stored);
        Assert.Equal("1", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReplacements"));
        Assert.Equal("10", await _database.QueryTextAsync("SELECT COUNT(*) FROM Meters"));
        Assert.Equal("11", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadings"));
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task AReadingCheckedBeforeAReplacementWasStored_IsRefusedWhenItIsSaved()
    {
        // The reading was checked while the meter was in service.
        var late = new MeterReading(Sub.Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(5), Kwh = 8500m }, ChargingSetup.Now);
        await ReplaceAsync();

        await Assert.ThrowsAsync<MeterNotInServiceException>(() => _database.ReadingRepository.AddAsync(late));

        Assert.Equal("2", await _database.QueryTextAsync($"SELECT COUNT(*) FROM MeterReadings WHERE MeterId = {Sub.Id}"));
    }

    [Fact]
    public async Task AChangeOfCabinetMadeFromAnOldCopyOfTheMeter_DoesNotUndoAReplacement()
    {
        var copy = (await _database.MeterRepository.GetByIdAsync(Sub.Id))!;
        await ReplaceAsync();
        copy.ChangeCabinetNumber(2);

        await _database.MeterRepository.UpdateCabinetNumberAsync(copy);

        var stored = (await _database.MeterRepository.GetByIdAsync(Sub.Id))!;
        Assert.Equal(Swap, stored.RetiredAt);
        Assert.Equal(2, stored.CabinetNumber);
    }

    [Fact]
    public async Task TheDatabaseItself_AllowsOneMeterInServiceAtAPlaceAndOnePerSerialNumber()
    {
        await _database.MeterRegister.ChangePhysicalDetailsAsync(Sub.Id, "SN-A", null);
        var replacement = await ReplaceAsync(serial: "SN-B");

        // Putting the old meter back in service next to the new one breaks the index of the charger.
        await Assert.ThrowsAsync<SqliteException>(() => _database.ExecuteSqlAsync($"UPDATE Meters SET RetiredAt = NULL WHERE Id = {Sub.Id}"));
        await Assert.ThrowsAsync<SqliteException>(
            () => _database.ExecuteSqlAsync($"UPDATE Meters SET SerialNumber = 'sn-b' WHERE Id = {_setup.SubMeters[1].Id}"));

        // A retired meter does not occupy its serial number.
        await _database.ExecuteSqlAsync($"UPDATE Meters SET SerialNumber = 'SN-A' WHERE Id = {_setup.SubMeters[1].Id}");
        Assert.NotEqual(0, replacement.Id);
    }

    [Fact]
    public async Task MetersAndReadingsWithAReplacement_CannotBeRemovedFromTheDatabase()
    {
        var replacement = await ReplaceAsync();

        await Assert.ThrowsAsync<SqliteException>(
            () => _database.ExecuteSqlAsync($"PRAGMA foreign_keys = ON; DELETE FROM Meters WHERE Id = {replacement.NewMeterId}"));
        await Assert.ThrowsAsync<SqliteException>(
            () => _database.ExecuteSqlAsync($"PRAGMA foreign_keys = ON; DELETE FROM MeterReadings WHERE Id = {replacement.EndReadingId}"));
    }

    [Fact]
    public async Task CorrectionDeletionAndRestore_WorkAfterAReplacement()
    {
        var replacement = await ReplaceAsync();
        var end = (await _database.Charging.GetReadingsAsync(Sub.Id))[^1];

        await _database.Charging.CorrectReadingAsync(end.Id, new MeterReadingDetails { ReadAt = Swap, Kwh = 8460m }, "Lest feil");
        await _database.Charging.DeleteReadingAsync(end.Id, "Usikker");
        await _database.Charging.RestoreReadingAsync(end.Id, "Kontrollert");
        await Assert.ThrowsAsync<MeterReplacementTimeException>(() => _database.Charging.CorrectReadingAsync(
            end.Id, new MeterReadingDetails { ReadAt = Swap.AddHours(-1), Kwh = 8460m }, "Annet tidspunkt"));

        var history = (await _database.Charging.GetReadingHistoryAsync(Sub.Id)).Single();
        Assert.Equal(end.PublicId, history.Reading.PublicId);
        Assert.Equal([8450m, 8460m, 8460m], history.Revisions.Select(revision => revision.Kwh));
        Assert.Equal(8460m, history.Reading.Kwh);
        Assert.NotEqual(0, replacement.Id);
    }

    private Task<string?> ReadingRowAsync(int readingId)
    {
        return _database.QueryTextAsync(
            "SELECT PublicId || ' ' || MeterId || ' ' || ReadAt || ' ' || Kwh || ' ' || RegisteredAt || ' ' || UpdatedAt || ' ' || ifnull(DeletedAt, '-')"
            + $" || ' ' || (SELECT COUNT(*) FROM MeterReadingRevisions WHERE ReadingId = {readingId}) FROM MeterReadings WHERE Id = {readingId}");
    }

    [Fact]
    public async Task AnAnnulment_LeavesAReadingRegisteredLaterAtTheSameTimeExactlyAsStored()
    {
        var replacement = await ReplaceAsync(oldEnd: null);
        var later = await _database.Charging.RegisterReadingAsync(Sub.Id, new MeterReadingDetails { ReadAt = Swap, Kwh = 8452m });
        var before = await ReadingRowAsync(later.Id);

        await _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil");

        Assert.Equal(before, await ReadingRowAsync(later.Id));
        Assert.Equal("1", await _database.QueryTextAsync("SELECT COUNT(*) FROM MeterReadingRevisions"));
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task AnAnnulmentRefusedBecauseOfALaterStartReading_ChangesNothing()
    {
        await _database.MeterRegister.LinkExternalIdAsync(Sub.Id, "Ladeavlesning", AppId, ChargingSetup.At(40));
        var replacement = await ReplaceAsync(newStart: null);
        await _database.Charging.RegisterReadingAsync(replacement.NewMeterId, new MeterReadingDetails { ReadAt = Swap, Kwh = 3m });
        var before = await EverythingAsync();

        var refused = await Assert.ThrowsAsync<MeterRegisterException>(
            () => _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil"));

        Assert.Equal(MeterRegisterProblem.NewMeterHasReadings, refused.Problem);
        Assert.Equal(before, await EverythingAsync());
        await AssertTheDatabaseIsSoundAsync();
    }

    [Theory]
    [InlineData("UPDATE ON MeterReplacements")]
    [InlineData("UPDATE ON MeterReadings")]
    [InlineData("INSERT ON MeterReadingRevisions")]
    public async Task AFailedAnnulmentOfCorrectedReadings_KeepsTheValuesAndTheHistory(string failingStep)
    {
        var replacement = await ReplaceAsync(newStart: 5m);
        await _database.Charging.CorrectReadingAsync(
            replacement.StartReadingId!.Value, new MeterReadingDetails { ReadAt = Swap, Kwh = 6m }, "Lest feil");
        var before = await EverythingAsync();
        await _database.ExecuteSqlAsync($"CREATE TRIGGER FailStep BEFORE {failingStep} BEGIN SELECT RAISE(ABORT, 'simulated failure'); END");

        await Assert.ThrowsAnyAsync<Exception>(() => _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil"));

        Assert.Equal(before, await EverythingAsync());
        await _database.ExecuteSqlAsync("DROP TRIGGER FailStep");
        await _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil");
        var history = (await _database.Charging.GetReadingHistoryAsync(replacement.NewMeterId)).Single();
        Assert.Equal([5m, 6m], history.Revisions.Select(revision => revision.Kwh));
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task ACorrectionCheckedBeforeAnAnnulmentWasStored_IsRefusedWhenItIsSaved()
    {
        var replacement = await ReplaceAsync();
        var end = (await _database.ReadingRepository.GetByIdAsync(replacement.EndReadingId!.Value))!;
        var revision = MeterReadingRevision.Capture(end, 1, MeterReadingChangeKind.Corrected, "Lest feil", ChargingSetup.Now);
        end.Correct(new MeterReadingDetails { ReadAt = Swap, Kwh = 8460m }, ChargingSetup.Now);
        await _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil");
        var before = await EverythingAsync();

        await Assert.ThrowsAsync<MeterReadingChangedException>(() => _database.ReadingRepository.SaveChangeAsync(end, revision));

        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task AStartReadingCheckedBeforeAnAnnulmentWasStored_IsRefusedWhenItIsSaved()
    {
        var replacement = await ReplaceAsync(newStart: null);
        var late = new MeterReading(replacement.NewMeterId, new MeterReadingDetails { ReadAt = Swap, Kwh = 3m }, ChargingSetup.Now);
        await _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil");
        var before = await EverythingAsync();

        await Assert.ThrowsAsync<MeterNotInServiceException>(() => _database.ReadingRepository.AddAsync(late));

        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task AnAnnulmentAndAStartReadingAtTheSameTime_NeverLoseTheReading()
    {
        var replacement = await ReplaceAsync(newStart: null);

        var annulment = Task.Run(async () =>
        {
            try
            {
                await _database.MeterRegister.AnnulReplacementAsync(replacement.Id, "Feil");
                return true;
            }
            catch (MeterRegisterException exception) when (exception.Problem == MeterRegisterProblem.NewMeterHasReadings)
            {
                return false;
            }
        });
        var registration = Task.Run(async () =>
        {
            try
            {
                await _database.Charging.RegisterReadingAsync(replacement.NewMeterId, new MeterReadingDetails { ReadAt = Swap, Kwh = 3m });
                return true;
            }
            catch (MeterNotInServiceException)
            {
                return false;
            }
        });
        var annulled = await annulment;
        var registered = await registration;

        // One of the two wins. A stored reading is never deleted, and never left on a meter that was not installed.
        Assert.NotEqual(annulled, registered);
        Assert.Equal(
            registered ? "1" : "0",
            await _database.QueryTextAsync($"SELECT COUNT(*) FROM MeterReadings WHERE MeterId = {replacement.NewMeterId} AND DeletedAt IS NULL"));
        await AssertTheDatabaseIsSoundAsync();
    }

    [Fact]
    public async Task ABackupWithAReplacement_HoldsEveryRow()
    {
        await _database.MeterRegister.LinkExternalIdAsync(Sub.Id, "Ladeavlesning", AppId, ChargingSetup.At(40));
        await ReplaceAsync();
        var copy = Path.Combine(Path.GetDirectoryName(_database.DatabasePath)!, "kopi.db");

        await DatabaseTestFiles.CopyAsync(_database.DatabasePath, copy);

        Assert.Equal(await DatabaseTestFiles.SnapshotAsync(_database.DatabasePath), await DatabaseTestFiles.SnapshotAsync(copy));
        Assert.Empty(DatabaseBackupValidator.FindProblems(copy));
    }
}
