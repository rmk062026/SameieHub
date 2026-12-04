namespace SameieHub.Domain;

public enum MeterReadingChangeKind
{
    Corrected = 1,
    Deleted = 2,
    Restored = 3
}

/// <summary>
/// One change of a meter reading: what the reading said before the change, when it was changed and why. Revisions are only
/// ever added. The first revision of a reading therefore holds the values it was registered with.
/// </summary>
public class MeterReadingRevision
{
    public const int MaxReasonLength = 500;

    public int Id { get; private set; }

    public int ReadingId { get; private set; }

    public Guid ReadingPublicId { get; private set; }

    public int MeterId { get; private set; }

    /// <summary>1 for the first change of the reading, then 2, 3 and so on.</summary>
    public int RevisionNumber { get; private set; }

    public MeterReadingChangeKind ChangeKind { get; private set; }

    /// <summary>UTC. The read time before the change.</summary>
    public DateTime ReadAt { get; private set; }

    /// <summary>The meter value before the change.</summary>
    public decimal Kwh { get; private set; }

    /// <summary>The notes before the change.</summary>
    public string? Notes { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime ChangedAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    // Used by EF Core when it reads a revision from the database.
    private MeterReadingRevision()
    {
    }

    /// <summary>Records the values of a reading as they are now, so it must be called before the reading is changed.</summary>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    public static MeterReadingRevision Capture(
        MeterReading reading,
        int revisionNumber,
        MeterReadingChangeKind changeKind,
        string reason,
        DateTime changedAt)
    {
        TextRules.EnsurePositiveId(reading.Id, nameof(reading));
        TextRules.EnsurePositiveId(revisionNumber, nameof(revisionNumber));
        TextRules.EnsureUtc(changedAt, nameof(changedAt));

        return new MeterReadingRevision
        {
            ReadingId = reading.Id,
            ReadingPublicId = reading.PublicId,
            MeterId = reading.MeterId,
            RevisionNumber = revisionNumber,
            ChangeKind = changeKind,
            ReadAt = reading.ReadAt,
            Kwh = reading.Kwh,
            Notes = reading.Notes,
            ChangedAt = changedAt,
            Reason = TextRules.NormalizeRequired(reason, MaxReasonLength, nameof(Reason))
        };
    }

    /// <summary>Called by a repository when the revision is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The revision already has an Id.");
        }

        Id = id;
    }
}

/// <summary>A reading that has been changed at least once, with its revisions in the order they were made.</summary>
/// <param name="Reading">The reading as it is now. It can be deleted.</param>
public record MeterReadingHistory(MeterReading Reading, IReadOnlyList<MeterReadingRevision> Revisions);
