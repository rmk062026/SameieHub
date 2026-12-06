namespace SameieHub.Domain;

/// <summary>A sub meter in service in a fuse cabinet, with its charger and housing unit when they are known.</summary>
public record CabinetMeter(Meter Meter, EvCharger? Charger, HousingUnit? Unit);

/// <summary>A fuse cabinet with the sub meters in service in it. A cabinet exists as long as a meter sits in it.</summary>
public record FuseCabinet(int Number, IReadOnlyList<CabinetMeter> Meters);

/// <summary>One statement of the sub meter count as it is listed in the history.</summary>
/// <param name="ValidUntil">When the next statement takes over, or null while this one holds.</param>
/// <param name="IsSuperseded">Another statement with the same time was registered later, so this one only counts as history.</param>
public record FacilitySetupRow(FacilitySetup Setup, DateTime? ValidUntil, bool IsCurrent, bool IsSuperseded);

/// <summary>How the stated count compares with the registered places with a sub meter.</summary>
public enum SubMeterCountStatus
{
    /// <summary>No count has been stated. The count is not assumed from what is registered.</summary>
    NotStated = 1,

    Matches = 2,

    /// <summary>The stated count is higher: a meter is installed but not registered, or it has been taken out without a new statement.</summary>
    FewerRegistered = 3,

    /// <summary>More places are registered than stated, which is a mistake in the set-up or an old statement.</summary>
    MoreRegistered = 4
}

/// <summary>
/// The structure of the facility now: housing units, chargers and physical meters are counted apart, the sub meters are
/// grouped by fuse cabinet, and the count that has been stated is set beside what is registered. Calculated, nothing is stored.
/// </summary>
public record FacilityOverview
{
    private static readonly StringComparer AddressComparer =
        StringComparer.Create(new System.Globalization.CultureInfo("nb-NO"), ignoreCase: true);

    public int HousingUnitCount { get; init; }

    public int ChargerCount { get; init; }

    /// <summary>The places with a sub meter in service. A place is counted once, however many meters it has had.</summary>
    public int RegisteredSubMeterCount { get; init; }

    /// <summary>The physical sub meters in service. Today it equals <see cref="RegisteredSubMeterCount"/>, since a place has one.</summary>
    public int PhysicalSubMeterCount { get; init; }

    public Meter? MainMeter { get; init; }

    public IReadOnlyList<FuseCabinet> Cabinets { get; init; } = [];

    /// <summary>The statement that holds now, or null when none has been made.</summary>
    public FacilitySetup? CurrentSetup { get; init; }

    /// <summary>The statement with the latest check at the facility, or null when the meters have never been counted there.</summary>
    public FacilitySetup? LatestPhysicalCheck { get; init; }

    public SubMeterCountStatus Status { get; init; }

    /// <summary>All statements, the one that holds now and the latest first.</summary>
    public IReadOnlyList<FacilitySetupRow> History { get; init; } = [];

    /// <summary>The stated count minus the registered places. Null when no count is stated.</summary>
    public int? Deviation => CurrentSetup == null ? null : CurrentSetup.SubMeterCount - RegisteredSubMeterCount;

    /// <summary>True when the count that was checked at the facility differs from the registered places now.</summary>
    public bool CheckedCountDiffersFromRegistered => LatestPhysicalCheck != null && LatestPhysicalCheck.SubMeterCount != RegisteredSubMeterCount;

    public static FacilityOverview Create(
        IEnumerable<HousingUnit> housingUnits,
        IEnumerable<EvCharger> chargers,
        IEnumerable<Meter> meters,
        IEnumerable<FacilitySetup> setups,
        DateTime now)
    {
        var unitList = housingUnits.ToList();
        var chargerList = chargers.ToList();
        var meterList = meters.ToList();
        var setupList = setups.ToList();

        var subMetersInService = meterList.Where(meter => !meter.IsMain && meter.IsInService).ToList();
        var cabinets = new List<FuseCabinet>();
        foreach (var group in subMetersInService.GroupBy(meter => meter.CabinetNumber ?? 0).OrderBy(group => group.Key))
        {
            var inCabinet = group.Select(meter => ToCabinetMeter(meter, chargerList, unitList))
                .OrderBy(item => item.Unit?.Address, AddressComparer)
                .ThenBy(item => item.Meter.Id)
                .ToList();
            cabinets.Add(new FuseCabinet(group.Key, inCabinet));
        }

        var registered = subMetersInService.Select(meter => meter.EvChargerId).Distinct().Count();
        var current = FacilitySetupHistory.EffectiveAt(setupList, now);

        return new FacilityOverview
        {
            HousingUnitCount = unitList.Count,
            ChargerCount = chargerList.Count,
            RegisteredSubMeterCount = registered,
            PhysicalSubMeterCount = subMetersInService.Count,
            MainMeter = meterList.FirstOrDefault(meter => meter.IsMain && meter.IsInService),
            Cabinets = cabinets,
            CurrentSetup = current,
            LatestPhysicalCheck = LatestCheck(setupList),
            Status = StatusOf(current, registered),
            History = HistoryRows(setupList, current)
        };
    }

    private static CabinetMeter ToCabinetMeter(Meter meter, List<EvCharger> chargers, List<HousingUnit> units)
    {
        var charger = chargers.FirstOrDefault(existing => existing.Id == meter.EvChargerId);
        var unit = charger == null ? null : units.FirstOrDefault(existing => existing.Id == charger.HousingUnitId);

        return new CabinetMeter(meter, charger, unit);
    }

    private static SubMeterCountStatus StatusOf(FacilitySetup? current, int registered)
    {
        if (current == null)
        {
            return SubMeterCountStatus.NotStated;
        }

        if (current.SubMeterCount == registered)
        {
            return SubMeterCountStatus.Matches;
        }

        return current.SubMeterCount > registered ? SubMeterCountStatus.FewerRegistered : SubMeterCountStatus.MoreRegistered;
    }

    private static FacilitySetup? LatestCheck(List<FacilitySetup> setups)
    {
        FacilitySetup? latest = null;

        foreach (var setup in setups.Where(setup => setup.PhysicallyVerifiedAt != null))
        {
            if (latest == null || setup.PhysicallyVerifiedAt > latest.PhysicallyVerifiedAt
                || (setup.PhysicallyVerifiedAt == latest.PhysicallyVerifiedAt && setup.Id > latest.Id))
            {
                latest = setup;
            }
        }

        return latest;
    }

    private static List<FacilitySetupRow> HistoryRows(List<FacilitySetup> setups, FacilitySetup? current)
    {
        var rows = new List<FacilitySetupRow>();

        foreach (var setup in setups.OrderByDescending(existing => existing.ValidFrom).ThenByDescending(existing => existing.Id))
        {
            var superseded = FacilitySetupHistory.IsSupersededByTheSameTime(setup, setups);
            DateTime? validUntil = null;
            if (!superseded)
            {
                var next = setups.Where(other => other.ValidFrom > setup.ValidFrom).OrderBy(other => other.ValidFrom).FirstOrDefault();
                validUntil = next?.ValidFrom;
            }

            rows.Add(new FacilitySetupRow(setup, validUntil, current != null && current.Id == setup.Id, superseded));
        }

        return rows;
    }
}
