using SameieHub.Domain;
using SameieHub.Tests.Fakes;

namespace SameieHub.Tests.Domain;

/// <summary>An annulment takes back what the replacement registered, and nothing that was registered on its own.</summary>
public class ReplacementAnnulmentTests
{
    private const string AnnulReason = "Registrert på feil lader";

    private readonly FakeMeterRepository _meters = new();
    private readonly FakeMeterReadingRepository _readings = new();
    private readonly FakeHousingUnitRepository _units = new();
    private readonly ManualTimeProvider _clock = new(new DateTime(2026, 11, 18, 10, 30, 0, DateTimeKind.Utc));
    private readonly ChargingService _charging;
    private readonly MeterRegisterService _register;

    private Meter _old = default!;
    private Meter _new = default!;
    private MeterReplacement _replacement = default!;

    public ReplacementAnnulmentTests()
    {
        _charging = new ChargingService(
            new FakeChargingFacilityRepository(_meters), new FakeEvChargerRepository(_meters), _meters, _readings, _units, _clock);
        _register = new MeterRegisterService(new FakeMeterRegisterRepository(_meters, _readings), _clock);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private DateTime At(int daysAgo) => Now.Date.AddDays(-daysAgo).AddHours(8);

    private DateTime Swap => At(10);

    private static MeterReadingDetails Reading(DateTime readAt, decimal kwh) => new() { ReadAt = readAt, Kwh = kwh };

    /// <summary>One charger whose meter was read 30 days ago (8300) and replaced 10 days ago.</summary>
    private async Task ReplaceAsync(decimal? oldEnd = 8450m, decimal? newStart = 0m)
    {
        await _charging.SetUpFacilityAsync("Ladeanlegg");
        var unit = new HousingUnit("Fiktivdalen 1");
        await _units.AddAsync(unit);
        var charger = await _charging.RegisterChargerAsync(unit.Id, new EvChargerDetails { ChargerNumber = "L1" }, 1);
        _old = (await _charging.GetSubMeterAsync(charger.Id))!;
        await _charging.RegisterReadingAsync(_old.Id, Reading(At(30), 8300m));

        _replacement = await _register.ReplaceMeterAsync(_old.Id, InMemoryMeterRegister.Details(Swap, oldEnd, newStart));
        _new = (await _meters.GetByIdAsync(_replacement.NewMeterId))!;
    }

    private Task AnnulAsync() => _register.AnnulReplacementAsync(_replacement.Id, AnnulReason);

    private async Task AssertTheAnnulmentIsRefusedAndNothingChangedAsync()
    {
        var before = await StateAsync();

        var refused = await Assert.ThrowsAsync<MeterRegisterException>(AnnulAsync);

        Assert.Equal(MeterRegisterProblem.NewMeterHasReadings, refused.Problem);
        Assert.Equal(before, await StateAsync());
    }

    private async Task<string> StateAsync()
    {
        var register = await _register.GetAsync();
        var meters = register.Meters.Select(meter => $"{meter.Id} {meter.InstalledAt:O} {meter.RetiredAt:O}");
        var readings = register.Readings.OrderBy(reading => reading.Id).Select(reading => $"{reading.Id} {reading.Kwh} {reading.UpdatedAt:O}");
        var replacements = register.Replacements.Select(replacement => $"{replacement.Id} {replacement.AnnulledAt:O}");

        return string.Join("|", meters.Concat(readings).Concat(replacements)) + $"|revisions {register.Revisions.Count}";
    }

    private async Task<MeterReadingHistory> HistoryOfAsync(MeterReading reading)
    {
        return (await _charging.GetReadingHistoryAsync(reading.MeterId)).Single(history => history.Reading.Id == reading.Id);
    }

    private async Task<MeterReading> StoredAsync(int readingId) => (await _readings.GetByIdAsync(readingId))!;

    // What the replacement registered

    [Fact]
    public async Task WithBothValues_ExactlyTheTwoReadingsOfTheReplacementAreDeletedWithHistory()
    {
        await ReplaceAsync();
        var main = (await _charging.GetMainMeterAsync())!;
        var independent = await _charging.RegisterReadingAsync(main.Id, Reading(Swap, 10000m));
        var earlier = (await _charging.GetReadingsAsync(_old.Id))[0];

        await AnnulAsync();

        foreach (var id in new[] { _replacement.EndReadingId!.Value, _replacement.StartReadingId!.Value })
        {
            var reading = await StoredAsync(id);
            Assert.True(reading.IsDeleted);
            var revision = Assert.Single((await HistoryOfAsync(reading)).Revisions);
            Assert.Equal((MeterReadingChangeKind.Deleted, AnnulReason), (revision.ChangeKind, revision.Reason));
        }

        Assert.Equal(earlier.Id, Assert.Single(await _charging.GetReadingsAsync(_old.Id)).Id);
        Assert.Equal(independent.Id, Assert.Single(await _charging.GetReadingsAsync(main.Id)).Id);
        Assert.Empty(await _charging.GetReadingHistoryAsync(main.Id));
    }

    [Fact]
    public async Task WithoutAStartValue_OnlyTheEndReadingIsDeleted()
    {
        await ReplaceAsync(newStart: null);

        await AnnulAsync();

        Assert.True((await StoredAsync(_replacement.EndReadingId!.Value)).IsDeleted);
        Assert.Equal([8300m], (await _charging.GetReadingsAsync(_old.Id)).Select(reading => reading.Kwh));
    }

    [Fact]
    public async Task WithoutAnEndValue_OnlyTheStartReadingIsDeleted()
    {
        await ReplaceAsync(oldEnd: null);

        await AnnulAsync();

        Assert.True((await StoredAsync(_replacement.StartReadingId!.Value)).IsDeleted);
        Assert.Equal([8300m], (await _charging.GetReadingsAsync(_old.Id)).Select(reading => reading.Kwh));
        Assert.Empty(await _charging.GetReadingHistoryAsync(_old.Id));
    }

    // Registered later, at the same time

    [Fact]
    public async Task AReadingOfTheOldMeterRegisteredLaterAtTheSameTime_IsLeftAsItIs()
    {
        await ReplaceAsync(oldEnd: null);
        var later = await _charging.RegisterReadingAsync(_old.Id, Reading(Swap, 8452m));

        await AnnulAsync();

        var stored = await StoredAsync(later.Id);
        Assert.False(stored.IsDeleted);
        Assert.Equal((Swap, 8452m, later.UpdatedAt), (stored.ReadAt, stored.Kwh, stored.UpdatedAt));
        Assert.Empty(await _charging.GetReadingHistoryAsync(_old.Id));
        Assert.True((await _meters.GetByIdAsync(_old.Id))!.IsInService);
    }

    [Fact]
    public async Task AReadingOfTheNewMeterRegisteredLaterAtTheSameTime_StopsTheAnnulment()
    {
        await ReplaceAsync(newStart: null);
        await _charging.RegisterReadingAsync(_new.Id, Reading(Swap, 3m));

        await AssertTheAnnulmentIsRefusedAndNothingChangedAsync();
    }

    [Fact]
    public async Task WhenTheUserHasDeletedThatReading_TheAnnulmentLeavesItsHistoryAlone()
    {
        await ReplaceAsync(newStart: null);
        var later = await _charging.RegisterReadingAsync(_new.Id, Reading(Swap, 3m));
        await _charging.DeleteReadingAsync(later.Id, "Hørte ikke til");

        await AnnulAsync();

        var revision = Assert.Single((await HistoryOfAsync(later)).Revisions);
        Assert.Equal("Hørte ikke til", revision.Reason);
        Assert.True((await _meters.GetByIdAsync(_new.Id))!.IsAnnulled);
    }

    [Fact]
    public async Task ValuesFilledInAfterAReplacementWithoutReadings_AreNeverDeletedByTheAnnulment()
    {
        await ReplaceAsync(oldEnd: null, newStart: null);
        var onOld = await _charging.RegisterReadingAsync(_old.Id, Reading(Swap, 8452m));
        var onNew = await _charging.RegisterReadingAsync(_new.Id, Reading(Swap, 0m));

        await AssertTheAnnulmentIsRefusedAndNothingChangedAsync();
        await _charging.DeleteReadingAsync(onNew.Id, "Registrert på feil måler");
        await AnnulAsync();

        Assert.Equal(onOld.Id, (await _charging.GetReadingsAsync(_old.Id))[^1].Id);
        Assert.Empty(await _charging.GetReadingHistoryAsync(_old.Id));
    }

    [Fact]
    public async Task AStartReadingThatWasDeletedAndRegisteredAnew_StopsTheAnnulment()
    {
        await ReplaceAsync();
        await _charging.DeleteReadingAsync(_replacement.StartReadingId!.Value, "Registrerer på nytt");
        await _charging.RegisterReadingAsync(_new.Id, Reading(Swap, 1m));

        await AssertTheAnnulmentIsRefusedAndNothingChangedAsync();
    }

    [Fact]
    public async Task AnEndReadingThatWasDeletedAndRegisteredAnew_LeavesBothAsTheyAre()
    {
        await ReplaceAsync();
        var end = await StoredAsync(_replacement.EndReadingId!.Value);
        await _charging.DeleteReadingAsync(end.Id, "Registrerer på nytt");
        var anew = await _charging.RegisterReadingAsync(_old.Id, Reading(Swap, 8455m));

        await AnnulAsync();

        Assert.False((await StoredAsync(anew.Id)).IsDeleted);
        var history = await HistoryOfAsync(end);
        Assert.True(history.Reading.IsDeleted);
        Assert.Equal("Registrerer på nytt", Assert.Single(history.Revisions).Reason);
    }

    // The readings of the replacement, changed later

    [Fact]
    public async Task CorrectedReadingsOfTheReplacement_AreDeletedWithEveryEarlierValueKept()
    {
        await ReplaceAsync();
        var end = _replacement.EndReadingId!.Value;
        var start = _replacement.StartReadingId!.Value;
        await _charging.CorrectReadingAsync(end, Reading(Swap, 8460m), "Lest feil");
        await _charging.CorrectReadingAsync(start, Reading(Swap, 2m), "Lest feil");

        await AnnulAsync();

        var ofEnd = (await HistoryOfAsync(await StoredAsync(end))).Revisions;
        var ofStart = (await HistoryOfAsync(await StoredAsync(start))).Revisions;
        Assert.Equal([(1, MeterReadingChangeKind.Corrected, 8450m), (2, MeterReadingChangeKind.Deleted, 8460m)],
            ofEnd.Select(revision => (revision.RevisionNumber, revision.ChangeKind, revision.Kwh)));
        Assert.Equal([(1, MeterReadingChangeKind.Corrected, 0m), (2, MeterReadingChangeKind.Deleted, 2m)],
            ofStart.Select(revision => (revision.RevisionNumber, revision.ChangeKind, revision.Kwh)));
    }

    [Fact]
    public async Task DeletedReadingsOfTheReplacement_GetNoFurtherChange()
    {
        await ReplaceAsync();
        var end = _replacement.EndReadingId!.Value;
        var start = _replacement.StartReadingId!.Value;
        await _charging.DeleteReadingAsync(end, "Usikker");
        await _charging.DeleteReadingAsync(start, "Usikker");
        var changedAt = (await StoredAsync(end)).UpdatedAt;
        _clock.Advance(TimeSpan.FromHours(1));

        await AnnulAsync();

        Assert.Equal(changedAt, (await StoredAsync(end)).UpdatedAt);
        Assert.Single((await HistoryOfAsync(await StoredAsync(end))).Revisions);
        Assert.Single((await HistoryOfAsync(await StoredAsync(start))).Revisions);
    }

    [Fact]
    public async Task ARestoredStartReading_IsStillTheOneOfTheReplacement()
    {
        await ReplaceAsync();
        var start = _replacement.StartReadingId!.Value;
        await _charging.DeleteReadingAsync(start, "Usikker");
        await _charging.RestoreReadingAsync(start, "Riktig likevel");

        await AnnulAsync();

        var history = await HistoryOfAsync(await StoredAsync(start));
        Assert.True(history.Reading.IsDeleted);
        Assert.Equal([1, 2, 3], history.Revisions.Select(revision => revision.RevisionNumber));
    }
}
