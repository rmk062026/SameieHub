namespace SameieHub.Domain;

/// <summary>A housing unit can have only one charger in this version.</summary>
public class EvChargerAlreadyExistsException : InvalidOperationException
{
    public EvChargerAlreadyExistsException(int housingUnitId, Exception? innerException = null)
        : base($"Housing unit {housingUnitId} already has a charger.", innerException)
    {
    }
}

/// <summary>Only one charging facility is supported in this version.</summary>
public class ChargingFacilityAlreadyExistsException : InvalidOperationException
{
    public ChargingFacilityAlreadyExistsException()
        : base("A charging facility already exists. Only one facility is supported.")
    {
    }
}

/// <summary>The reading was changed by someone else between it was read and the new change was stored.</summary>
public class MeterReadingChangedException : InvalidOperationException
{
    public MeterReadingChangedException(Exception? innerException = null)
        : base("The reading was changed in the meantime.", innerException)
    {
    }
}

/// <summary>The time is outside the period in which the physical meter was in service.</summary>
public class MeterNotInServiceException : ArgumentException
{
    public MeterNotInServiceException(Meter meter)
        : base("The meter was not in service at this time.", nameof(MeterReadingDetails.ReadAt))
    {
        MeterId = meter.Id;
        InstalledAt = meter.InstalledAt;
        RetiredAt = meter.RetiredAt;
        IsAnnulled = meter.IsAnnulled;
    }

    public int MeterId { get; }

    /// <summary>UTC, or null when unknown.</summary>
    public DateTime? InstalledAt { get; }

    /// <summary>UTC, or null while the meter is in service.</summary>
    public DateTime? RetiredAt { get; }

    public bool IsAnnulled { get; }
}

/// <summary>
/// The reading is the end reading of a replaced meter or the start reading of its successor. Its value can be corrected,
/// but its time is the time of the replacement.
/// </summary>
public class MeterReplacementTimeException : ArgumentException
{
    public MeterReplacementTimeException()
        : base("The time of a reading made at a meter replacement cannot be changed.", nameof(MeterReadingDetails.ReadAt))
    {
    }
}

public enum MeterRegisterProblem
{
    /// <summary>The meter has already been replaced, or its installation is annulled.</summary>
    MeterNotInService,

    /// <summary>The replacement time is not after the installation of the old meter.</summary>
    NotAfterInstallation,

    /// <summary>The old meter has a reading at or after the replacement time.</summary>
    ReadingsAtOrAfterReplacement,

    /// <summary>The new meter cannot have the serial number of the meter it replaces.</summary>
    SameSerialNumber,

    /// <summary>Another meter in service has the serial number.</summary>
    SerialNumberInUse,

    /// <summary>The replacement has already been annulled.</summary>
    AlreadyAnnulled,

    /// <summary>The new meter has been replaced itself, so that replacement must be annulled first.</summary>
    NewMeterReplaced,

    /// <summary>The new meter has other readings than the start reading the replacement registered.</summary>
    NewMeterHasReadings,

    /// <summary>The meter has a reading before the given installation time.</summary>
    ReadingsBeforeInstallation,

    /// <summary>The installation time was set by a replacement and cannot be changed.</summary>
    InstallationSetByReplacement,

    /// <summary>The external id is already linked to a meter in an overlapping period.</summary>
    ExternalIdOverlap,

    /// <summary>The meter already has a link from the same source in an overlapping period.</summary>
    MeterLinkOverlap,

    /// <summary>A link of the old meter starts at or after the replacement time.</summary>
    LinkStartsAfterReplacement,

    /// <summary>A link period is outside the period in which the meter was in service.</summary>
    LinkOutsideService
}

/// <summary>A rule for the physical meters, their replacements or their external links is broken. Nothing is stored.</summary>
public class MeterRegisterException : InvalidOperationException
{
    public MeterRegisterException(MeterRegisterProblem problem, Exception? innerException = null)
        : base($"The change of the meters is not allowed: {problem}.", innerException)
    {
        Problem = problem;
    }

    public MeterRegisterProblem Problem { get; }
}

/// <summary>
/// A reading does not fit in the chronology: a meter only counts up, so a later reading cannot be lower
/// than an earlier one.
/// </summary>
public class MeterReadingSequenceException : InvalidOperationException
{
    public MeterReadingSequenceException(bool isLowerThanEarlier, MeterReading neighbour)
        : base(isLowerThanEarlier
            ? $"The reading is lower than the earlier reading of {neighbour.ReadAt:u} ({neighbour.Kwh} kWh)."
            : $"The reading is higher than the later reading of {neighbour.ReadAt:u} ({neighbour.Kwh} kWh).")
    {
        IsLowerThanEarlier = isLowerThanEarlier;
        NeighbourReadAt = neighbour.ReadAt;
        NeighbourKwh = neighbour.Kwh;
    }

    private MeterReadingSequenceException(MeterReadingSequenceException original, int meterId)
        : base(original.Message)
    {
        IsLowerThanEarlier = original.IsLowerThanEarlier;
        NeighbourReadAt = original.NeighbourReadAt;
        NeighbourKwh = original.NeighbourKwh;
        MeterId = meterId;
    }

    /// <summary>The meter the reading belongs to, when known. A reading set tells which of its meters has the problem.</summary>
    public int? MeterId { get; }

    /// <summary>The same error, tagged with the meter it concerns.</summary>
    public MeterReadingSequenceException ForMeter(int meterId)
    {
        return new MeterReadingSequenceException(this, meterId);
    }

    /// <summary>True when the value is lower than an earlier reading; false when it is higher than a later one.</summary>
    public bool IsLowerThanEarlier { get; }

    /// <summary>UTC.</summary>
    public DateTime NeighbourReadAt { get; }

    public decimal NeighbourKwh { get; }
}
