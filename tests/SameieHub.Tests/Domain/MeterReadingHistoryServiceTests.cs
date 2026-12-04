using SameieHub.Domain;
using SameieHub.Tests.Fakes;

namespace SameieHub.Tests.Domain;

public class MeterReadingHistoryServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 18, 10, 30, 0, DateTimeKind.Utc);

    private readonly FakeMeterReadingRepository _readings = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly ChargingService _service;

    public MeterReadingHistoryServiceTests()
    {
        var meters = new FakeMeterRepository();
        _service = new ChargingService(
            new FakeChargingFacilityRepository(meters),
            new FakeEvChargerRepository(meters),
            meters,
            _readings,
            new FakeHousingUnitRepository(),
            _time);
    }

    private async Task<Meter> MainMeterAsync()
    {
        await _service.SetUpFacilityAsync("Ladeanlegg");

        return (await _service.GetMainMeterAsync())!;
    }

    private static MeterReadingDetails Details(decimal kwh, int daysAgo, string? notes = null, int seconds = 0)
    {
        return new MeterReadingDetails { ReadAt = Now.Date.AddDays(-daysAgo).AddHours(8).AddSeconds(seconds), Kwh = kwh, Notes = notes };
    }

    // Corrections

    [Fact]
    public async Task Correct_StoresTheValuesFromBeforeAsARevision()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(1000.000001m, 10, "Først", seconds: 41));
        var before = reading.ToDetails();

        await _service.CorrectReadingAsync(reading.Id, Details(1000.5m, 10, "Rettet", seconds: 41), "  Lest feil siffer ");

        var revision = Assert.Single((await HistoryAsync(meter)).Single().Revisions);
        Assert.Equal(1, revision.RevisionNumber);
        Assert.Equal(MeterReadingChangeKind.Corrected, revision.ChangeKind);
        Assert.Equal(reading.PublicId, revision.ReadingPublicId);
        Assert.Equal(reading.Id, revision.ReadingId);
        Assert.Equal(meter.Id, revision.MeterId);
        Assert.Equal(before.ReadAt, revision.ReadAt);
        Assert.Equal(1000.000001m, revision.Kwh);
        Assert.Equal("Først", revision.Notes);
        Assert.Equal("Lest feil siffer", revision.Reason);
        Assert.Equal(Now, revision.ChangedAt);
    }

    [Fact]
    public async Task Correct_Twice_KeepsEveryEarlierValueInOrder()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));

        await _service.CorrectReadingAsync(reading.Id, Details(110m, 10), "Første retting");
        _time.Advance(TimeSpan.FromHours(1));
        await _service.CorrectReadingAsync(reading.Id, Details(120m, 10), "Andre retting");

        var history = (await HistoryAsync(meter)).Single();
        Assert.Equal([1, 2], history.Revisions.Select(revision => revision.RevisionNumber));
        Assert.Equal([100m, 110m], history.Revisions.Select(revision => revision.Kwh));
        Assert.Equal(120m, history.Reading.Kwh);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Correct_WithoutAReason_IsRejectedAndNothingChanges(string reason)
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _service.CorrectReadingAsync(reading.Id, Details(110m, 10), reason));

        Assert.Equal("Reason", exception.ParamName);
        Assert.Equal(100m, (await _service.GetReadingsAsync(meter.Id)).Single().Kwh);
        Assert.Empty(await HistoryAsync(meter));
    }

    [Fact]
    public async Task Correct_WithATooLongReason_IsRejected()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));
        var reason = new string('A', MeterReadingRevision.MaxReasonLength + 1);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _service.CorrectReadingAsync(reading.Id, Details(110m, 10), reason));

        Assert.Equal("Reason", exception.ParamName);
        Assert.Empty(await HistoryAsync(meter));
    }

    [Fact]
    public async Task Correct_WithNothingChanged_CreatesNoRevision()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10, "Merknad"));

        await _service.CorrectReadingAsync(reading.Id, Details(100m, 10, "  Merknad "), "Ingen endring");

        Assert.Empty(await HistoryAsync(meter));
    }

    [Fact]
    public async Task Correct_ThatBreaksTheChronology_CreatesNoRevision()
    {
        var meter = await MainMeterAsync();
        await _service.RegisterReadingAsync(meter.Id, Details(100m, 20));
        var later = await _service.RegisterReadingAsync(meter.Id, Details(200m, 10));

        await Assert.ThrowsAsync<MeterReadingSequenceException>(() => _service.CorrectReadingAsync(later.Id, Details(50m, 10), "Feil"));

        Assert.Empty(await HistoryAsync(meter));
    }

    [Fact]
    public async Task Correct_WithSevenDecimals_IsRejectedAndTheOriginalIsKept()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100.123456m, 10));

        await Assert.ThrowsAsync<ArgumentException>(() => _service.CorrectReadingAsync(reading.Id, Details(100.1234567m, 10), "Mer presis"));

        Assert.Equal(100.123456m, (await _service.GetReadingsAsync(meter.Id)).Single().Kwh);
        Assert.Empty(await HistoryAsync(meter));
    }

    // Logical deletion

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Delete_WithoutAReason_IsRejectedAndTheReadingStillCounts(string reason)
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _service.DeleteReadingAsync(reading.Id, reason));

        Assert.Equal("Reason", exception.ParamName);
        Assert.Single(await _service.GetReadingsAsync(meter.Id));
        Assert.Empty(await HistoryAsync(meter));
    }

    [Fact]
    public async Task Delete_TakesTheReadingOutOfTheCalculationsButKeepsItInTheHistory()
    {
        var meter = await MainMeterAsync();
        await _service.RegisterReadingAsync(meter.Id, Details(1000m, 30));
        var wrong = await _service.RegisterReadingAsync(meter.Id, Details(1100m, 20, "Feil måler"));
        await _service.RegisterReadingAsync(meter.Id, Details(1200m, 10));

        await _service.DeleteReadingAsync(wrong.Id, "Registrert på feil måler");

        var active = await _service.GetReadingsAsync(meter.Id);
        Assert.Equal([1000m, 1200m], active.Select(reading => reading.Kwh));
        Assert.DoesNotContain(await _service.GetAllReadingsAsync(), reading => reading.Id == wrong.Id);

        var history = (await HistoryAsync(meter)).Single();
        Assert.True(history.Reading.IsDeleted);
        Assert.Equal(1100m, history.Reading.Kwh);
        var revision = history.Revisions.Single();
        Assert.Equal(MeterReadingChangeKind.Deleted, revision.ChangeKind);
        Assert.Equal(1100m, revision.Kwh);
        Assert.Equal("Feil måler", revision.Notes);
        Assert.Equal("Registrert på feil måler", revision.Reason);
    }

    [Fact]
    public async Task ADeletedReading_DoesNotBlockANewReadingAtTheSameTimeOrLimitItsValue()
    {
        var meter = await MainMeterAsync();
        var wrong = await _service.RegisterReadingAsync(meter.Id, Details(9000m, 10));
        await _service.DeleteReadingAsync(wrong.Id, "Feil verdi");

        var replacement = await _service.RegisterReadingAsync(meter.Id, Details(900m, 10));

        Assert.Equal(900m, (await _service.GetReadingsAsync(meter.Id)).Single().Kwh);
        Assert.NotEqual(wrong.PublicId, replacement.PublicId);
    }

    [Fact]
    public async Task ADeletedReading_CannotBeDeletedAgainOrCorrected()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));
        await _service.DeleteReadingAsync(reading.Id, "Feil");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.DeleteReadingAsync(reading.Id, "Igjen"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.CorrectReadingAsync(reading.Id, Details(110m, 10), "Rett"));

        Assert.Single((await HistoryAsync(meter)).Single().Revisions);
    }

    [Fact]
    public async Task Delete_UnknownReading_ThrowsKeyNotFound()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.DeleteReadingAsync(999, "Feil"));
    }

    // Restoring

    [Fact]
    public async Task Restore_BringsTheReadingBackAndAddsARevision()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));
        await _service.DeleteReadingAsync(reading.Id, "Trodde den var feil");

        await _service.RestoreReadingAsync(reading.Id, "Den var riktig");

        Assert.Equal(100m, (await _service.GetReadingsAsync(meter.Id)).Single().Kwh);
        var history = (await HistoryAsync(meter)).Single();
        Assert.False(history.Reading.IsDeleted);
        Assert.Equal(
            [MeterReadingChangeKind.Deleted, MeterReadingChangeKind.Restored],
            history.Revisions.Select(revision => revision.ChangeKind));
        Assert.Equal("Den var riktig", history.Revisions[1].Reason);
    }

    [Fact]
    public async Task Restore_WithoutAReason_IsRejected()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));
        await _service.DeleteReadingAsync(reading.Id, "Feil");

        await Assert.ThrowsAsync<ArgumentException>(() => _service.RestoreReadingAsync(reading.Id, " "));

        Assert.Empty(await _service.GetReadingsAsync(meter.Id));
    }

    [Fact]
    public async Task Restore_WhenAnotherReadingHasTakenTheTime_IsRejected()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));
        await _service.DeleteReadingAsync(reading.Id, "Feil");
        await _service.RegisterReadingAsync(meter.Id, Details(90m, 10));

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _service.RestoreReadingAsync(reading.Id, "Angre"));

        Assert.Equal("ReadAt", exception.ParamName);
        Assert.Single(await _service.GetReadingsAsync(meter.Id));
    }

    [Fact]
    public async Task Restore_ThatNoLongerFitsTheChronology_IsRejected()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(500m, 20));
        await _service.DeleteReadingAsync(reading.Id, "Feil");
        await _service.RegisterReadingAsync(meter.Id, Details(200m, 10));

        await Assert.ThrowsAsync<MeterReadingSequenceException>(() => _service.RestoreReadingAsync(reading.Id, "Angre"));

        Assert.True((await HistoryAsync(meter)).Single().Reading.IsDeleted);
    }

    [Fact]
    public async Task Restore_AReadingThatIsNotDeleted_IsRejected()
    {
        var meter = await MainMeterAsync();
        var reading = await _service.RegisterReadingAsync(meter.Id, Details(100m, 10));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RestoreReadingAsync(reading.Id, "Angre"));
    }

    private Task<IReadOnlyList<MeterReadingHistory>> HistoryAsync(Meter meter) => _service.GetReadingHistoryAsync(meter.Id);
}
