namespace SameieHub.Domain;

/// <summary>What the user states when a physical meter has been replaced.</summary>
public record MeterReplacementDetails
{
    /// <summary>UTC. The time of the replacement, and of both readings.</summary>
    public required DateTime ReplacedAt { get; init; }

    public required string Reason { get; init; }

    /// <summary>The serial number of the new meter. Null when it is not known.</summary>
    public string? NewSerialNumber { get; init; }

    /// <summary>What the old meter showed when it was removed. Null only together with <see cref="OldEndNotRead"/>.</summary>
    public decimal? OldEndKwh { get; init; }

    /// <summary>The user states that the old meter was not read. Nothing is estimated in its place.</summary>
    public bool OldEndNotRead { get; init; }

    /// <summary>What the new meter showed when it was put in. Null only together with <see cref="NewStartNotRead"/>.</summary>
    public decimal? NewStartKwh { get; init; }

    /// <summary>The user states that the new meter was not read. It is not assumed to start at zero.</summary>
    public bool NewStartNotRead { get; init; }
}

/// <summary>
/// One replacement of a physical meter by another at the same place. A replacement that was registered by mistake is
/// annulled with a reason; the row is kept.
/// </summary>
public class MeterReplacement
{
    public const int MaxReasonLength = 500;

    public int Id { get; private set; }

    public int OldMeterId { get; private set; }

    public int NewMeterId { get; private set; }

    /// <summary>UTC. The old meter is in service until this time, the new one from this time.</summary>
    public DateTime ReplacedAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    /// <summary>UTC. When the replacement was registered in SameieHub.</summary>
    public DateTime RegisteredAt { get; private set; }

    /// <summary>The end reading of the old meter registered with the replacement, or null when it was not read.</summary>
    public int? EndReadingId { get; private set; }

    /// <summary>The start reading of the new meter registered with the replacement, or null when it was not read.</summary>
    public int? StartReadingId { get; private set; }

    /// <summary>UTC. Set when the replacement is annulled.</summary>
    public DateTime? AnnulledAt { get; private set; }

    public string? AnnulReason { get; private set; }

    public bool IsAnnulled => AnnulledAt != null;

    // Used by EF Core when it reads a replacement from the database.
    private MeterReplacement()
    {
    }

    /// <summary>The readings must be stored first, so they have their Ids.</summary>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    public MeterReplacement(
        int oldMeterId,
        int newMeterId,
        DateTime replacedAt,
        string reason,
        MeterReading? endReading,
        MeterReading? startReading,
        DateTime registeredAt)
    {
        TextRules.EnsurePositiveId(oldMeterId, nameof(oldMeterId));
        TextRules.EnsurePositiveId(newMeterId, nameof(newMeterId));
        TextRules.EnsureUtc(replacedAt, nameof(replacedAt));
        TextRules.EnsureUtc(registeredAt, nameof(registeredAt));
        EnsureBoundaryReading(endReading, oldMeterId, replacedAt, nameof(endReading));
        EnsureBoundaryReading(startReading, newMeterId, replacedAt, nameof(startReading));

        OldMeterId = oldMeterId;
        NewMeterId = newMeterId;
        ReplacedAt = replacedAt;
        Reason = NormalizeReason(reason);
        RegisteredAt = registeredAt;
        EndReadingId = endReading?.Id;
        StartReadingId = startReading?.Id;
    }

    /// <exception cref="InvalidOperationException">The replacement is already annulled.</exception>
    public void Annul(string reason, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        if (IsAnnulled)
        {
            throw new InvalidOperationException("The replacement is already annulled.");
        }

        AnnulReason = NormalizeReason(reason);
        AnnulledAt = now;
    }

    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    public static string NormalizeReason(string? reason)
    {
        return TextRules.NormalizeRequired(reason, MaxReasonLength, nameof(Reason));
    }

    /// <summary>Called by a repository when the replacement is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The replacement already has an Id.");
        }

        Id = id;
    }

    private static void EnsureBoundaryReading(MeterReading? reading, int meterId, DateTime replacedAt, string paramName)
    {
        if (reading != null && (reading.Id <= 0 || reading.MeterId != meterId || reading.ReadAt != replacedAt))
        {
            throw new ArgumentException("The reading is not a stored reading of the meter at the replacement time.", paramName);
        }
    }
}
