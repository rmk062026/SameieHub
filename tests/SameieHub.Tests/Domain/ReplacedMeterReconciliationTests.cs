using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

/// <summary>Consumption in a period in which a physical meter was replaced. A value is never subtracted from another meter's.</summary>
public class ReplacedMeterReconciliationTests
{
    private static readonly DateTime Start = new(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Swap = new(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryMeterRegister _register = new();
    private readonly Meter _main;
    private readonly Meter _sub;
    private readonly Meter _other;

    public ReplacedMeterReconciliationTests()
    {
        _main = _register.AddMainMeter();
        _sub = _register.AddSubMeter(1);
        _other = _register.AddSubMeter(2);

        _register.Read(_main, Start, 10000m);
        _register.Read(_sub, Start, 8300m);
        _register.Read(_other, Start, 100m);
    }

    private ChargingReconciliation Reconcile(DateTime? from = null, DateTime? to = null, int expected = 2)
    {
        return ChargingReconciler.Reconcile(
            _register.Meters, _register.Chargers, _register.Readings.Where(reading => !reading.IsDeleted),
            TestSetups.Only(expected), from ?? Start, to ?? End, MeterHistory.DefaultTolerance);
    }

    private void ReadTheOthersAtTheEnd()
    {
        _register.Read(_main, End, 10400m);
        _register.Read(_other, End, 110m);
    }

    [Fact]
    public void AReplacedPlace_SumsWhatEachPhysicalMeterMeasured()
    {
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);
        _register.Read(newMeter, End, 125m);
        ReadTheOthersAtTheEnd();

        var result = Reconcile();

        var place = result.SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);
        Assert.Equal(275m, place.Consumption.Kwh);
        Assert.Equal(285m, result.SubMeterKwh);
        Assert.Equal(115m, result.Difference);
        Assert.True(result.IsComplete);
        Assert.False(result.HasApproximateReadings);
        Assert.Same(newMeter, place.Meter);
        Assert.Equal([_sub.Id, newMeter.Id], place.Consumption.Segments.Select(segment => segment.Meter.Id));
        Assert.Equal([150m, 125m], place.Consumption.Segments.Select(segment => segment.Consumption.Kwh!.Value));
    }

    [Fact]
    public void AReplacedPlace_IsOnePlaceWhenCountingSubMeters()
    {
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);
        _register.Read(newMeter, End, 125m);
        ReadTheOthersAtTheEnd();

        var result = Reconcile();

        Assert.Equal(2, result.SubMeters.Count);
        Assert.Equal(2, result.ConfiguredSubMeterCount);
        Assert.True(result.HasAllExpectedSubMeters);
    }

    [Theory]
    [InlineData(null, "0")]
    [InlineData("8450", null)]
    [InlineData(null, null)]
    public void AMissingValueAtTheReplacement_MakesThePeriodIncompleteAndNothingIsEstimated(string? oldEnd, string? newStart)
    {
        var newMeter = _register.Replace(_sub, Swap, Value(oldEnd), Value(newStart));
        _register.Read(newMeter, End, 125m);
        ReadTheOthersAtTheEnd();

        var result = Reconcile();

        var place = result.SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);
        Assert.Null(place.Consumption.Kwh);
        Assert.NotEqual(MeterConsumptionState.Documented, place.Consumption.State);
        Assert.False(result.IsComplete);
        Assert.Null(result.Difference);
        Assert.Contains(place, result.MissingMeters);
        Assert.Equal(10m, result.SubMeterKwh);
    }

    [Fact]
    public void AReadingCloseToTheReplacement_DoesNotStandInForTheMissingValue()
    {
        _register.Read(_sub, Swap.AddHours(-2), 8449m);
        var newMeter = _register.Replace(_sub, Swap, null, 0m);
        _register.Read(newMeter, End, 125m);
        ReadTheOthersAtTheEnd();

        var place = Reconcile().SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);

        Assert.Null(place.Consumption.Kwh);
        Assert.Equal(MeterConsumptionState.MissingEnd, place.Consumption.Segments[0].Consumption.State);
    }

    [Fact]
    public void AMissingValueRegisteredLaterAtTheReplacement_CompletesThePeriod()
    {
        var newMeter = _register.Replace(_sub, Swap, null, 0m);
        _register.Read(newMeter, End, 125m);
        ReadTheOthersAtTheEnd();
        _register.Read(_sub, Swap, 8450m);

        Assert.Equal(285m, Reconcile().SubMeterKwh);
        Assert.True(Reconcile().IsComplete);
    }

    [Fact]
    public void PeriodsBeforeAndAfterTheReplacement_UseOnlyTheMeterThatWasThere()
    {
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);
        _register.Read(_main, Swap, 10200m);
        _register.Read(_other, Swap, 105m);
        _register.Read(newMeter, End, 125m);
        ReadTheOthersAtTheEnd();

        var before = Reconcile(Start, Swap).SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);
        var after = Reconcile(Swap, End).SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);

        Assert.Equal(150m, before.Consumption.Kwh);
        Assert.Same(_register.Meters[1], before.Meter);
        Assert.Single(before.Consumption.Segments);
        Assert.Equal(125m, after.Consumption.Kwh);
        Assert.Same(newMeter, after.Meter);
        Assert.Single(after.Consumption.Segments);
    }

    [Fact]
    public void AReplacementOfTheMainMeter_SumsBothMainMeters()
    {
        _register.Read(_sub, End, 8400m);
        _register.Read(_other, End, 110m);
        var newMain = _register.Replace(_main, Swap, 10150m, 5m);
        _register.Read(newMain, End, 205m);

        var result = Reconcile();

        Assert.Equal(350m, result.MainKwh);
        Assert.Equal(240m, result.Difference);
        Assert.True(result.IsComplete);
        Assert.Same(newMain, result.Main!.Meter);
    }

    [Fact]
    public void TheMainMeterPeriods_HaveOneTimeForTheTwoReadingsOfAReplacement()
    {
        var newMain = _register.Replace(_main, Swap, 10150m, 5m);
        _register.Read(newMain, End, 205m);

        var periods = ChargingReconciler.MainMeterPeriods(_register.Readings.Where(reading => reading.MeterId == _main.Id || reading.MeterId == newMain.Id));

        Assert.Equal([new ReconciliationPeriod(Start, Swap), new ReconciliationPeriod(Swap, End)], periods);
    }

    [Fact]
    public void TwoReplacementsInOnePeriod_SumThreeMeters()
    {
        var second = _register.Replace(_sub, Swap, 8450m, 0m);
        var third = _register.Replace(second, Swap.AddDays(5), 40m, 7m);
        _register.Read(third, End, 17m);
        ReadTheOthersAtTheEnd();

        var place = Reconcile().SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);

        Assert.Equal(200m, place.Consumption.Kwh);
        Assert.Equal(3, place.Consumption.Segments.Count);
    }

    [Fact]
    public void AnAnnulledReplacement_LeavesNoTraceInTheCalculation()
    {
        _register.Replace(_sub, Swap, 8450m, 0m);
        _register.Annul();
        _register.Read(_sub, End, 8500m);
        ReadTheOthersAtTheEnd();

        var result = Reconcile();

        var place = result.SubMeters.Single(line => line.Charger!.Id == _sub.EvChargerId);
        Assert.Equal(200m, place.Consumption.Kwh);
        Assert.Single(place.Consumption.Segments);
        Assert.Equal(2, result.SubMeters.Count);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public void TwoMetersInServiceAtOnePlace_AreNotMergedAndNeverComplete()
    {
        var duplicate = _register.AddSubMeter(3);
        typeof(Meter).GetProperty(nameof(Meter.EvChargerId))!.SetValue(duplicate, _sub.EvChargerId);
        _register.Read(duplicate, Start, 1m);
        _register.Read(duplicate, End, 2m);
        _register.Read(_sub, End, 8400m);
        ReadTheOthersAtTheEnd();

        var result = Reconcile();

        Assert.Equal(3, result.SubMeters.Count);
        Assert.False(result.IsComplete);
    }

    private static decimal? Value(string? text) => text == null ? null : decimal.Parse(text);
}
