using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

/// <summary>Reconciliation of facilities with any number of sub meters, and with a count that changes over time.</summary>
public class FlexibleFacilityReconciliationTests
{
    private static readonly DateTime Start = new(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Middle = new(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryMeterRegister _register = new();
    private readonly Meter _main;

    public FlexibleFacilityReconciliationTests()
    {
        _main = _register.AddMainMeter();
        _register.Read(_main, Start, 1000m);
        _register.Read(_main, End, 1500m);
    }

    private List<Meter> AddSubMeters(int count, bool readAtEnd = true)
    {
        var meters = new List<Meter>();
        for (var unit = 1; unit <= count; unit++)
        {
            var meter = _register.AddSubMeter(unit);
            _register.Read(meter, Start, 100m);
            if (readAtEnd)
            {
                _register.Read(meter, End, 140m);
            }

            meters.Add(meter);
        }

        return meters;
    }

    private ChargingReconciliation Reconcile(params FacilitySetup[] setups)
    {
        return ChargingReconciler.Reconcile(
            _register.Meters, _register.Chargers, _register.Readings.Where(reading => !reading.IsDeleted),
            setups, Start, End, MeterHistory.DefaultTolerance);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(12)]
    public void AFacilityWithAnyNumberOfSubMeters_IsCompleteWhenTheyAreAllRead(int count)
    {
        AddSubMeters(count);

        var result = Reconcile(TestSetups.Declared(count));

        Assert.True(result.IsComplete);
        Assert.Equal(count, result.ExpectedSubMeterCount);
        Assert.Equal(count, result.ReadSubMeterCount);
        Assert.Equal(0, result.MissingSubMeterCount);
        Assert.Equal(40m * count, result.SubMeterKwh);
        Assert.Equal(500m - 40m * count, result.Difference);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(12)]
    public void OneSubMeterThatIsNotRead_MakesThePeriodIncompleteAndIsNotCountedAsZero(int count)
    {
        var meters = AddSubMeters(count);
        _register.Readings.RemoveAll(reading => reading.MeterId == meters[0].Id && reading.ReadAt == End);

        var result = Reconcile(TestSetups.Declared(count));

        Assert.False(result.IsComplete);
        Assert.Equal(count - 1, result.ReadSubMeterCount);
        Assert.Null(result.Difference);
        Assert.Equal(40m * (count - 1), result.SubMeterKwh);
        Assert.Single(result.MissingMeters);
    }

    [Fact]
    public void ASubMeterThatWasReadAndUsedNothing_CountsAsAReadMeterWithZero()
    {
        var meters = AddSubMeters(2);
        _register.Readings.RemoveAll(reading => reading.MeterId == meters[1].Id && reading.ReadAt == End);
        _register.Read(meters[1], End, 100m);

        var result = Reconcile(TestSetups.Declared(2));

        Assert.True(result.IsComplete);
        Assert.Equal(2, result.ReadSubMeterCount);
        Assert.Equal(40m, result.SubMeterKwh);
        Assert.Equal(0m, result.SubMeters.Single(line => line.Meter.Id == meters[1].Id).Consumption.Kwh);
    }

    [Fact]
    public void StatedMoreThanRegistered_IsIncompleteAndTheMissingMetersAreCountedSeparately()
    {
        AddSubMeters(7);

        var result = Reconcile(TestSetups.Declared(8));

        Assert.False(result.IsComplete);
        Assert.Equal(8, result.ExpectedSubMeterCount);
        Assert.Equal(7, result.ReadSubMeterCount);
        Assert.Equal(1, result.MissingSubMeterCount);
        Assert.Null(result.Difference);
    }

    [Fact]
    public void StatedFewerThanRegistered_IsIncompleteAndTheExtraMetersAreReported()
    {
        AddSubMeters(3);

        var result = Reconcile(TestSetups.Declared(2));

        Assert.False(result.IsComplete);
        Assert.Equal(1, result.ExtraSubMeterCount);
        Assert.Null(result.Difference);
    }

    [Fact]
    public void WithoutAStatement_ThePeriodIsIncomplete_EvenWhenEveryRegisteredMeterIsRead()
    {
        AddSubMeters(4);

        var result = Reconcile();

        Assert.False(result.HasDeclaration);
        Assert.False(result.IsComplete);
        Assert.Null(result.Difference);
    }

    [Fact]
    public void ACountThatWasNotCheckedAtTheFacility_IsCompleteButMarkedAsNotChecked()
    {
        AddSubMeters(4);

        var unchecked_ = Reconcile(TestSetups.Declared(4, verified: false));
        var checkedCount = Reconcile(TestSetups.Declared(4, verified: true));

        Assert.True(unchecked_.IsComplete);
        Assert.False(unchecked_.IsCountPhysicallyVerified);
        Assert.True(checkedCount.IsComplete);
        Assert.True(checkedCount.IsCountPhysicallyVerified);
    }

    [Fact]
    public void ASubMeterOfAnUnusedCharger_StillCountsAndStillNeedsAReading()
    {
        var meters = AddSubMeters(2);
        _register.Readings.RemoveAll(reading => reading.MeterId == meters[1].Id && reading.ReadAt == End);

        var result = Reconcile(TestSetups.Declared(2));

        Assert.False(result.IsComplete);
        Assert.Equal(2, result.ExpectedSubMeterCount);
    }

    [Fact]
    public void ANewStatementTakesEffectFromItsTime_AndTheEarlierOneHoldsBefore()
    {
        AddSubMeters(2);
        var third = _register.AddSubMeter(3);
        third.ChangePhysicalDetails(null, Middle);
        _register.Read(third, Middle, 5m);
        _register.Read(third, End, 25m);

        var result = Reconcile(TestSetups.Declared(2, id: 1), TestSetups.Declared(3, Middle, id: 2));

        Assert.True(result.IsComplete);
        Assert.Equal(3, result.SubMeters.Count);
        Assert.Equal(20m, result.SubMeters.Single(line => line.Meter.Id == third.Id).Consumption.Kwh);
        Assert.Equal(100m, result.SubMeterKwh);
        Assert.Equal([2, 3], result.Intervals.Select(interval => interval.RegisteredPlaces));
    }

    [Fact]
    public void ASubMeterRemovedInThePeriod_IsReadExactlyWhenItWasRemoved()
    {
        var meters = AddSubMeters(3, readAtEnd: true);
        _register.Readings.RemoveAll(reading => reading.MeterId == meters[2].Id && reading.ReadAt == End);
        meters[2].Retire(Middle);
        _register.Read(meters[2], Middle, 120m);

        var result = Reconcile(TestSetups.Declared(3, id: 1), TestSetups.Declared(2, Middle.AddMinutes(1), id: 2));

        Assert.True(result.IsComplete);
        Assert.Equal(20m, result.SubMeters.Single(line => line.Meter.Id == meters[2].Id).Consumption.Kwh);
    }

    [Fact]
    public void AHistoricalPeriod_UsesTheStatementThatHeldThen_NotTheLatestOne()
    {
        AddSubMeters(2);
        var from = Start;
        var to = Start.AddDays(5);
        _register.Read(_main, to, 1100m);
        foreach (var meter in _register.Meters.Where(meter => !meter.IsMain))
        {
            _register.Read(meter, to, 110m);
        }

        var laterStatement = TestSetups.Declared(5, Start.AddDays(10), id: 2);
        var result = ChargingReconciler.Reconcile(
            _register.Meters, _register.Chargers, _register.Readings, [TestSetups.Declared(2, id: 1), laterStatement],
            from, to, MeterHistory.DefaultTolerance);

        Assert.True(result.IsComplete);
        Assert.Equal(2, result.ExpectedSubMeterCount);
    }
}
