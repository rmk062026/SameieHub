namespace SameieHub.Domain;

public enum FacilitySetupSource
{
    /// <summary>The user stated the count.</summary>
    Entered = 1,

    /// <summary>Made when version 1 was upgraded and exactly eight sub meters were registered. An assumption, not a check.</summary>
    TransferredFromVersion1 = 2
}

/// <summary>
/// A statement of how many places with a sub meter the facility has, valid from a time. Statements are only ever added: a new
/// one replaces the earlier ones from its <see cref="ValidFrom"/>, and the earlier ones stay as history. The count is never
/// derived from housing units, chargers or readings, so a meter that is installed but not registered can be discovered.
/// </summary>
public class FacilitySetup
{
    public const int MaxReasonLength = 500;
    public const int MaxSubMeterCount = 1000;

    public int Id { get; private set; }

    public int ChargingFacilityId { get; private set; }

    /// <summary>UTC. The statement holds from this time until a statement with a later time replaces it.</summary>
    public DateTime ValidFrom { get; private set; }

    /// <summary>The number of places with a sub meter that are installed and in operation.</summary>
    public int SubMeterCount { get; private set; }

    /// <summary>UTC. When the statement was confirmed, which is when it was registered in SameieHub.</summary>
    public DateTime ConfirmedAt { get; private set; }

    /// <summary>UTC. When the count was checked at the facility by counting the meters. Null when it was not.</summary>
    public DateTime? PhysicallyVerifiedAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public FacilitySetupSource Source { get; private set; }

    public bool IsPhysicallyVerified => PhysicallyVerifiedAt != null;

    // Used by EF Core when it reads a statement from the database.
    private FacilitySetup()
    {
    }

    /// <exception cref="ArgumentException">
    /// A value is invalid (ParamName "ValidFrom", "SubMeterCount", "PhysicallyVerifiedAt" or "Reason").
    /// </exception>
    public FacilitySetup(
        int chargingFacilityId,
        DateTime validFrom,
        int subMeterCount,
        DateTime? physicallyVerifiedAt,
        string reason,
        DateTime confirmedAt)
    {
        TextRules.EnsurePositiveId(chargingFacilityId, nameof(chargingFacilityId));
        TextRules.EnsureUtc(confirmedAt, nameof(confirmedAt));
        EnsureTime(validFrom, confirmedAt, nameof(ValidFrom));

        if (subMeterCount < 0 || subMeterCount > MaxSubMeterCount)
        {
            throw new ArgumentException($"SubMeterCount must be between 0 and {MaxSubMeterCount}.", nameof(SubMeterCount));
        }

        if (physicallyVerifiedAt != null)
        {
            EnsureTime(physicallyVerifiedAt.Value, confirmedAt, nameof(PhysicallyVerifiedAt));
        }

        ChargingFacilityId = chargingFacilityId;
        ValidFrom = validFrom;
        SubMeterCount = subMeterCount;
        PhysicallyVerifiedAt = physicallyVerifiedAt;
        Reason = TextRules.NormalizeRequired(reason, MaxReasonLength, nameof(Reason));
        ConfirmedAt = confirmedAt;
        Source = FacilitySetupSource.Entered;
    }

    /// <summary>Called by a repository when the statement is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The statement already has an Id.");
        }

        Id = id;
    }

    private static void EnsureTime(DateTime time, DateTime now, string paramName)
    {
        if (time.Kind != DateTimeKind.Utc || time < MeterReading.MinReadAt || time > now)
        {
            throw new ArgumentException("The time must be a UTC time that is not in the future.", paramName);
        }
    }
}

/// <summary>Which statement of the count holds at a time.</summary>
public static class FacilitySetupHistory
{
    /// <summary>
    /// The statement that holds at the time: the one with the latest <see cref="FacilitySetup.ValidFrom"/> that is not after it.
    /// When two have the same time, the one registered last holds. Null when no statement covers the time.
    /// </summary>
    public static FacilitySetup? EffectiveAt(IEnumerable<FacilitySetup> setups, DateTime time)
    {
        FacilitySetup? effective = null;

        foreach (var setup in setups)
        {
            if (setup.ValidFrom > time)
            {
                continue;
            }

            if (effective == null || setup.ValidFrom > effective.ValidFrom
                || (setup.ValidFrom == effective.ValidFrom && setup.Id > effective.Id))
            {
                effective = setup;
            }
        }

        return effective;
    }

    /// <summary>The statements that are replaced by another one with the same time. They only count as history.</summary>
    public static bool IsSupersededByTheSameTime(FacilitySetup setup, IEnumerable<FacilitySetup> setups)
    {
        foreach (var other in setups)
        {
            if (other.ValidFrom == setup.ValidFrom && other.Id > setup.Id)
            {
                return true;
            }
        }

        return false;
    }
}
