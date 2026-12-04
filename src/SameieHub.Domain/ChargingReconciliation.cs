namespace SameieHub.Domain;

/// <summary>What one physical meter measured of a period.</summary>
/// <param name="From">The start of the meter's part of the period: the start of the period, or the replacement that put it there.</param>
/// <param name="To">The end of the meter's part: the end of the period, or the replacement that removed it.</param>
public record MeterSegment(Meter Meter, DateTime From, DateTime To, MeterConsumption Consumption);

/// <summary>
/// The consumption at one place (the main meter, or the sub meter of a charger) in a period: what each physical meter that
/// was there measured. It is documented only when every one of them is, and values of two meters are never subtracted.
/// </summary>
public record PlaceConsumption(IReadOnlyList<MeterSegment> Segments)
{
    /// <summary>Documented, or why the first meter that is not documented is not.</summary>
    public MeterConsumptionState State =>
        Segments.Select(segment => segment.Consumption.State)
            .FirstOrDefault(state => state != MeterConsumptionState.Documented, MeterConsumptionState.Documented);

    /// <summary>The sum over the meters, or null unless every one of them is documented.</summary>
    public decimal? Kwh => State == MeterConsumptionState.Documented ? Segments.Sum(segment => segment.Consumption.Kwh!.Value) : null;

    /// <summary>The reading used for the start of the period.</summary>
    public MeterReading? StartReading => Segments[0].Consumption.StartReading;

    /// <summary>The reading used for the end of the period. After a replacement it is a reading of another meter than the start.</summary>
    public MeterReading? EndReading => Segments[^1].Consumption.EndReading;

    public bool IsApproximate => Segments.Any(segment => segment.Consumption.IsApproximate);
}

/// <summary>One place in a reconciliation, with its charger when it is a sub meter.</summary>
/// <param name="Meter">The physical meter at the place at the end of the period.</param>
public record ReconciliationLine(Meter Meter, EvCharger? Charger, PlaceConsumption Consumption);

/// <summary>A period between two readings of the main meter.</summary>
public record ReconciliationPeriod(DateTime From, DateTime To);

/// <summary>
/// Compares what the main meter measured with the sum of the sub meters in the same period.
/// Nothing is estimated: when a meter has no reading near the start or the end of the period, the
/// reconciliation is incomplete and has no difference. A meter without readings is missing, never zero.
/// </summary>
public record ChargingReconciliation
{
    /// <summary>UTC.</summary>
    public required DateTime From { get; init; }

    /// <summary>UTC.</summary>
    public required DateTime To { get; init; }

    public required TimeSpan Tolerance { get; init; }

    public ReconciliationLine? Main { get; init; }

    public IReadOnlyList<ReconciliationLine> SubMeters { get; init; } = [];

    /// <summary>The consumption of the main meter, or null when it is not documented.</summary>
    public decimal? MainKwh { get; init; }

    /// <summary>The sum of the sub meters that are documented. Meters without documentation are not included.</summary>
    public decimal SubMeterKwh { get; init; }

    /// <summary>The meters (main and sub) that have no documented consumption in the period.</summary>
    public IReadOnlyList<ReconciliationLine> MissingMeters { get; init; } = [];

    /// <summary>
    /// True when the main meter and all expected sub meters are set up and documented in the period. It is never true
    /// just because the configured sub meters happen to have readings: fewer sub meters than expected is incomplete.
    /// </summary>
    public bool IsComplete { get; init; }

    /// <summary>How many places with a sub meter the facility should have (eight). A replaced meter is not a new place.</summary>
    public int ExpectedSubMeterCount { get; init; }

    /// <summary>
    /// How many sub meters are set up with their own charger. Two sub meters for the same charger count as one, and a
    /// sub meter whose charger is unknown does not count.
    /// </summary>
    public int ConfiguredSubMeterCount { get; init; }

    /// <summary>True when exactly the expected number of sub meters is set up, each with its own charger.</summary>
    public bool HasAllExpectedSubMeters { get; init; }

    /// <summary>How many expected sub meters are not set up at all (they are not listed in <see cref="MissingMeters"/>).</summary>
    public int MissingSubMeterCount => Math.Max(0, ExpectedSubMeterCount - ConfiguredSubMeterCount);

    /// <summary>
    /// True when at least one documented meter was read at a time other than exactly the start or end of the period.
    /// The figures are then for the intervals between the readings, not for exactly the period.
    /// </summary>
    public bool HasApproximateReadings { get; init; }

    /// <summary>Main meter consumption minus the sum of the sub meters. Null when the reconciliation is incomplete.</summary>
    public decimal? Difference { get; init; }

    /// <summary>The difference as a percent of the main meter consumption. Null when incomplete or when the main meter consumption is zero.</summary>
    public decimal? DifferencePercent { get; init; }
}

public static class ChargingReconciler
{
    /// <summary>
    /// Difference = main meter consumption − sum of the sub meter consumption. The result is only complete when
    /// <paramref name="expectedSubMeters"/> sub meters (by default the eight of the facility) are set up and documented.
    /// Percent = difference / main meter consumption × 100, when the main meter consumption is not zero.
    /// Every meter uses the reading nearest to the start and the end of the period, within the tolerance.
    /// <para>
    /// A place whose meter was replaced in the period is the sum of what each physical meter measured: the old one from the
    /// start to the replacement, the new one from the replacement to the end. At the replacement only a reading at exactly
    /// that time counts.
    /// </para>
    /// </summary>
    public static ChargingReconciliation Reconcile(
        IEnumerable<Meter> meters,
        IEnumerable<EvCharger> chargers,
        IEnumerable<MeterReading> readings,
        DateTime from,
        DateTime to,
        TimeSpan tolerance,
        int expectedSubMeters = ChargingFacility.ExpectedSubMeterCount)
    {
        var chargerById = chargers.ToDictionary(charger => charger.Id);
        var readingList = readings.ToList();
        var lines = new List<ReconciliationLine>();

        foreach (var metersAtPlace in GroupByPlace(meters, from, to))
        {
            var consumption = ConsumptionAtPlace(metersAtPlace, readingList, from, to, tolerance);
            var meter = metersAtPlace[^1];
            EvCharger? charger = null;
            if (meter.EvChargerId != null)
            {
                chargerById.TryGetValue(meter.EvChargerId.Value, out charger);
            }

            lines.Add(new ReconciliationLine(meter, charger, consumption));
        }

        var mainLines = lines.Where(line => line.Meter.IsMain).ToList();
        var main = mainLines.FirstOrDefault();
        var subMeters = lines.Where(line => !line.Meter.IsMain).ToList();
        var missing = lines.Where(line => line.Consumption.State != MeterConsumptionState.Documented).ToList();

        var subMeterKwh = 0m;
        foreach (var line in subMeters)
        {
            subMeterKwh += line.Consumption.Kwh ?? 0m;
        }

        // One configured sub meter per distinct charger; anything else (a shared or unknown charger) is not counted.
        var configuredChargers = new HashSet<int>();
        foreach (var line in subMeters)
        {
            if (line.Charger != null)
            {
                configuredChargers.Add(line.Charger.Id);
            }
        }

        var configuredSubMeters = configuredChargers.Count;
        var hasAllExpectedSubMeters = configuredSubMeters == expectedSubMeters && subMeters.Count == expectedSubMeters;

        var mainKwh = main?.Consumption.Kwh;
        var isComplete = mainLines.Count == 1 && hasAllExpectedSubMeters && missing.Count == 0;
        decimal? difference = isComplete ? mainKwh - subMeterKwh : null;
        decimal? percent = isComplete && mainKwh != 0m ? difference / mainKwh * 100m : null;

        var hasApproximateReadings = lines.SelectMany(line => line.Consumption.Segments)
            .Any(segment => segment.Consumption.State == MeterConsumptionState.Documented && segment.Consumption.IsApproximate);

        return new ChargingReconciliation
        {
            From = from,
            To = to,
            Tolerance = tolerance,
            Main = main,
            SubMeters = subMeters,
            MainKwh = mainKwh,
            SubMeterKwh = subMeterKwh,
            MissingMeters = missing,
            IsComplete = isComplete,
            ExpectedSubMeterCount = expectedSubMeters,
            ConfiguredSubMeterCount = configuredSubMeters,
            HasAllExpectedSubMeters = hasAllExpectedSubMeters,
            HasApproximateReadings = hasApproximateReadings,
            Difference = difference,
            DifferencePercent = percent
        };
    }

    /// <summary>
    /// The periods between consecutive readings of the main meter, oldest first. At a replacement of the main meter the two
    /// meters are read at the same time, which is one point in time.
    /// </summary>
    public static List<ReconciliationPeriod> MainMeterPeriods(IEnumerable<MeterReading> mainMeterReadings)
    {
        var times = mainMeterReadings.Select(reading => reading.ReadAt).Distinct().Order().ToList();
        var periods = new List<ReconciliationPeriod>();

        for (var index = 1; index < times.Count; index++)
        {
            periods.Add(new ReconciliationPeriod(times[index - 1], times[index]));
        }

        return periods;
    }

    /// <summary>
    /// The meters of each place that were there in the period, oldest first. Meters that do not follow each other through
    /// replacements are not merged: each is listed by itself, and the facility then has one place too many.
    /// </summary>
    private static List<List<Meter>> GroupByPlace(IEnumerable<Meter> meters, DateTime from, DateTime to)
    {
        var places = meters
            .Where(meter => !meter.IsAnnulled)
            .OrderBy(meter => meter.Id)
            .GroupBy(meter => (meter.ChargingFacilityId, meter.Kind, meter.EvChargerId));
        var groups = new List<List<Meter>>();

        foreach (var place in places)
        {
            var inOrder = place.OrderBy(meter => meter.InstalledAt ?? DateTime.MinValue).ThenBy(meter => meter.Id).ToList();
            if (!FollowEachOther(inOrder))
            {
                groups.AddRange(inOrder.Select(meter => new List<Meter> { meter }));
                continue;
            }

            var inPeriod = inOrder
                .Where(meter => (meter.RetiredAt == null || meter.RetiredAt > from) && (meter.InstalledAt == null || meter.InstalledAt < to))
                .ToList();

            // A place without a meter in the period is still listed, as missing.
            groups.Add(inPeriod.Count > 0 ? inPeriod : [inOrder[^1]]);
        }

        return groups;
    }

    private static bool FollowEachOther(List<Meter> inOrder)
    {
        for (var index = 1; index < inOrder.Count; index++)
        {
            if (inOrder[index - 1].RetiredAt == null || inOrder[index].InstalledAt != inOrder[index - 1].RetiredAt)
            {
                return false;
            }
        }

        return true;
    }

    private static PlaceConsumption ConsumptionAtPlace(
        List<Meter> meters, List<MeterReading> readings, DateTime from, DateTime to, TimeSpan tolerance)
    {
        var segments = new List<MeterSegment>();

        for (var index = 0; index < meters.Count; index++)
        {
            var meter = meters[index];
            var isFirst = index == 0;
            var isLast = index == meters.Count - 1;

            var segmentFrom = isFirst ? from : meter.InstalledAt!.Value;
            var segmentTo = isLast ? to : meter.RetiredAt!.Value;

            // Between two meters the time is known exactly, so no reading near it can stand in for a missing one.
            var consumption = MeterHistory.ConsumptionBetween(
                readings.Where(reading => reading.MeterId == meter.Id),
                segmentFrom,
                segmentTo,
                isFirst ? tolerance : TimeSpan.Zero,
                isLast ? tolerance : TimeSpan.Zero);

            segments.Add(new MeterSegment(meter, segmentFrom, segmentTo, consumption));
        }

        return new PlaceConsumption(segments);
    }
}
