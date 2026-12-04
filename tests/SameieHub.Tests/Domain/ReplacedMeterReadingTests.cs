using SameieHub.Domain;
using SameieHub.Tests.Fakes;

namespace SameieHub.Tests.Domain;

/// <summary>Registering, correcting, deleting and restoring readings of meters that have been replaced.</summary>
public class ReplacedMeterReadingTests
{
    private readonly FakeMeterRepository _meters = new();
    private readonly FakeMeterReadingRepository _readings = new();
    private readonly FakeHousingUnitRepository _units = new();
    private readonly ManualTimeProvider _clock = new(new DateTime(2026, 11, 18, 10, 30, 0, DateTimeKind.Utc));
    private readonly ChargingService _charging;
    private readonly MeterRegisterService _register;

    public ReplacedMeterReadingTests()
    {
        _charging = new ChargingService(
            new FakeChargingFacilityRepository(_meters), new FakeEvChargerRepository(_meters), _meters, _readings, _units, _clock);
        _register = new MeterRegisterService(new FakeMeterRegisterRepository(_meters, _readings), _clock);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private DateTime At(int daysAgo) => Now.Date.AddDays(-daysAgo).AddHours(8);

    private static MeterReadingDetails Reading(DateTime readAt, decimal kwh) => new() { ReadAt = readAt, Kwh = kwh };

    /// <summary>One charger whose meter was read 30 days ago (8300) and replaced 10 days ago (8450 and 0).</summary>
    private async Task<(Meter Old, Meter New, EvCharger Charger)> ReplacedAsync(decimal? oldEnd = 8450m, decimal? newStart = 0m)
    {
        await _charging.SetUpFacilityAsync("Ladeanlegg");
        var unit = new HousingUnit("Fiktivdalen 1");
        await _units.AddAsync(unit);
        var charger = await _charging.RegisterChargerAsync(unit.Id, new EvChargerDetails { ChargerNumber = "L1" }, 1);
        var old = (await _charging.GetSubMeterAsync(charger.Id))!;
        await _charging.RegisterReadingAsync(old.Id, Reading(At(30), 8300m));

        var replacement = await _register.ReplaceMeterAsync(old.Id, InMemoryMeterRegister.Details(At(10), oldEnd, newStart));

        return (old, (await _meters.GetByIdAsync(replacement.NewMeterId))!, charger);
    }

    [Fact]
    public async Task TheSubMeterOfACharger_IsTheOneInService()
    {
        var (old, replacement, charger) = await ReplacedAsync();

        Assert.Equal(replacement.Id, (await _charging.GetSubMeterAsync(charger.Id))!.Id);
        Assert.Equal(2, (await _charging.GetReadingsAsync(old.Id)).Count);
        Assert.Single(await _charging.GetReadingsAsync(replacement.Id));
    }

    [Fact]
    public async Task ANewMeterStartingAtZero_IsNotNegativeConsumption()
    {
        var (_, replacement, _) = await ReplacedAsync();

        await _charging.RegisterReadingAsync(replacement.Id, Reading(At(1), 125m));

        var intervals = MeterHistory.BuildIntervals(await _charging.GetReadingsAsync(replacement.Id));
        Assert.Equal(125m, Assert.Single(intervals).Kwh);
    }

    [Fact]
    public async Task AReadingOutsideTheServiceOfAMeter_IsRefused()
    {
        var (old, replacement, _) = await ReplacedAsync();

        var afterRemoval = await Assert.ThrowsAsync<MeterNotInServiceException>(
            () => _charging.RegisterReadingAsync(old.Id, Reading(At(5), 8500m)));
        var beforeInstallation = await Assert.ThrowsAsync<MeterNotInServiceException>(
            () => _charging.RegisterReadingAsync(replacement.Id, Reading(At(20), 0m)));

        Assert.Equal(nameof(MeterReadingDetails.ReadAt), afterRemoval.ParamName);
        Assert.Equal(replacement.Id, beforeInstallation.MeterId);
    }

    [Fact]
    public async Task AForgottenReadingFromBeforeTheReplacement_CanStillBeRegisteredOnTheOldMeter()
    {
        var (old, _, _) = await ReplacedAsync();

        await _charging.RegisterReadingAsync(old.Id, Reading(At(20), 8350m));

        Assert.Equal(3, (await _charging.GetReadingsAsync(old.Id)).Count);
    }

    [Fact]
    public async Task AMissingEndReading_CanBeRegisteredAtTheReplacementTime()
    {
        var (old, _, _) = await ReplacedAsync(oldEnd: null);

        await _charging.RegisterReadingAsync(old.Id, Reading(At(10), 8450m));

        Assert.Equal(2, (await _charging.GetReadingsAsync(old.Id)).Count);
    }

    [Fact]
    public async Task TheValueOfAReadingAtTheReplacement_CanBeCorrected()
    {
        var (old, _, _) = await ReplacedAsync();
        var end = (await _charging.GetReadingsAsync(old.Id))[^1];

        await _charging.CorrectReadingAsync(end.Id, Reading(At(10), 8452m), "Lest feil");

        Assert.Equal(8452m, (await _charging.GetReadingsAsync(old.Id))[^1].Kwh);
        var history = Assert.Single(await _charging.GetReadingHistoryAsync(old.Id));
        Assert.Equal(8450m, history.Revisions.Single().Kwh);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheTimeOfAReadingAtTheReplacement_CannotBeChanged(bool ofTheNewMeter)
    {
        var (old, replacement, _) = await ReplacedAsync();
        var reading = (await _charging.GetReadingsAsync(ofTheNewMeter ? replacement.Id : old.Id))[^1];
        var newTime = At(10).AddHours(ofTheNewMeter ? 1 : -1);

        await Assert.ThrowsAsync<MeterReplacementTimeException>(
            () => _charging.CorrectReadingAsync(reading.Id, Reading(newTime, reading.Kwh), "Feil tidspunkt"));
    }

    [Fact]
    public async Task AnEarlierReadingOfTheOldMeter_CanBeCorrected_ButNotMovedPastTheReplacement()
    {
        var (old, _, _) = await ReplacedAsync();
        var first = (await _charging.GetReadingsAsync(old.Id))[0];

        await _charging.CorrectReadingAsync(first.Id, Reading(At(29), 8301m), "Feil dag");

        await Assert.ThrowsAsync<MeterNotInServiceException>(
            () => _charging.CorrectReadingAsync(first.Id, Reading(At(9), 8301m), "Feil dag"));
    }

    [Fact]
    public async Task AReadingAtTheReplacement_CanBeDeletedAndRestored()
    {
        var (old, _, _) = await ReplacedAsync();
        var end = (await _charging.GetReadingsAsync(old.Id))[^1];

        await _charging.DeleteReadingAsync(end.Id, "Usikker verdi");
        Assert.Single(await _charging.GetReadingsAsync(old.Id));
        await _charging.RestoreReadingAsync(end.Id, "Verdien var riktig");

        Assert.Equal(2, (await _charging.GetReadingsAsync(old.Id)).Count);
    }

    [Fact]
    public async Task TheReadingsOfAnAnnulledMeter_CannotComeBack()
    {
        var (old, replacement, charger) = await ReplacedAsync();
        var start = (await _charging.GetReadingsAsync(replacement.Id)).Single();
        var id = (await _register.GetAsync()).Replacements.Single().Id;

        await _register.AnnulReplacementAsync(id, "Registrert ved en feil");

        Assert.Equal(old.Id, (await _charging.GetSubMeterAsync(charger.Id))!.Id);
        await Assert.ThrowsAsync<MeterNotInServiceException>(() => _charging.RestoreReadingAsync(start.Id, "Tilbake"));
        await Assert.ThrowsAsync<MeterNotInServiceException>(() => _charging.RegisterReadingAsync(replacement.Id, Reading(At(10), 0m)));
    }

    [Fact]
    public async Task ADeletedEndReading_CanBeRestoredOnTheOldMeterAfterAnAnnulment()
    {
        var (old, _, _) = await ReplacedAsync();
        var end = (await _charging.GetReadingsAsync(old.Id))[^1];
        await _register.AnnulReplacementAsync((await _register.GetAsync()).Replacements.Single().Id, "Ikke byttet likevel");

        await _charging.RestoreReadingAsync(end.Id, "Avlesningen var ekte");

        Assert.Equal([8300m, 8450m], (await _charging.GetReadingsAsync(old.Id)).Select(reading => reading.Kwh));
    }

    [Fact]
    public async Task AReadingSetAfterTheReplacement_CoversTheNewMeterOnly()
    {
        var (_, replacement, _) = await ReplacedAsync();

        var result = await _charging.RegisterReadingSetAsync(new MeterReadingSetDetails
        {
            ReadAt = At(1),
            MainMeterKwh = 100m,
            SubMeterKwh = new Dictionary<int, decimal?> { [replacement.Id] = 125m }
        });

        Assert.Equal(2, result.Lines.Count);
        Assert.Empty(result.MetersNotRead);
    }

    [Fact]
    public async Task AReadingSetWithAValueForAReplacedMeter_StoresNothing()
    {
        var (old, replacement, _) = await ReplacedAsync();

        var set = new MeterReadingSetDetails
        {
            ReadAt = At(1),
            MainMeterKwh = 100m,
            SubMeterKwh = new Dictionary<int, decimal?> { [old.Id] = 8500m, [replacement.Id] = 125m }
        };

        Assert.Equal(old.Id, (await Assert.ThrowsAsync<MeterNotInServiceException>(() => _charging.RegisterReadingSetAsync(set))).MeterId);
        Assert.Single(await _charging.GetReadingsAsync(replacement.Id));
    }

    [Fact]
    public async Task ABackdatedReadingSet_CoversTheMeterThatWasThen()
    {
        var (old, _, _) = await ReplacedAsync();

        var result = await _charging.RegisterReadingSetAsync(new MeterReadingSetDetails
        {
            ReadAt = At(20),
            SubMeterKwh = new Dictionary<int, decimal?> { [old.Id] = 8350m }
        });

        Assert.Equal([old.Id], result.Lines.Where(line => !line.Meter.IsMain).Select(line => line.Meter.Id));
    }

    [Fact]
    public async Task AfterAReplacementOfTheMainMeter_ThePeriodsGoAcrossIt()
    {
        await _charging.SetUpFacilityAsync("Ladeanlegg");
        var main = (await _charging.GetMainMeterAsync())!;
        await _charging.RegisterReadingAsync(main.Id, Reading(At(30), 1000m));
        var replacement = await _register.ReplaceMeterAsync(main.Id, InMemoryMeterRegister.Details(At(10), 1500m, 0m));

        var result = await _charging.RegisterReadingSetAsync(new MeterReadingSetDetails { ReadAt = At(1), MainMeterKwh = 70m });

        Assert.Equal(replacement.NewMeterId, (await _charging.GetMainMeterAsync())!.Id);
        Assert.Equal(new ReconciliationPeriod(At(10), At(1)), (await _charging.GetMainMeterPeriodsAsync())[^1]);
        Assert.Equal(70m, result.Reconciliation!.MainKwh);
        Assert.Equal(570m, (await _charging.ReconcileAsync(At(30), At(1))).MainKwh);
    }
}
