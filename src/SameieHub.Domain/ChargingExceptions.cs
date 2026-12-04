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
