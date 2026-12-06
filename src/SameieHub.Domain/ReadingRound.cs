namespace SameieHub.Domain;

public enum ReadingRoundStatus
{
    /// <summary>Open. Readings can be registered, corrected and checked.</summary>
    Draft = 1,

    /// <summary>Finished: every expected meter was read and the values were checked. Never changed back.</summary>
    Completed = 2,

    /// <summary>Abandoned. Its readings were taken out of all calculations, with the reason in their history.</summary>
    Cancelled = 3
}

/// <summary>
/// A reading round: the readings of the meters of the facility that were read at one time. A round is a record of its own,
/// but the readings in it are ordinary <see cref="MeterReading"/> objects that keep their identity and history; they are
/// tied to the round by a <see cref="ReadingRoundReading"/>. The round never holds a value.
/// </summary>
public class ReadingRound
{
    public const int MaxNotesLength = 500;

    /// <summary>Shorter than a revision reason, because the history of the readings adds a prefix to it.</summary>
    public const int MaxReasonLength = 450;

    public int Id { get; private set; }

    /// <summary>Identifies the round outside this database and in addresses. It never changes.</summary>
    public Guid PublicId { get; private set; }

    public int ChargingFacilityId { get; private set; }

    /// <summary>UTC, with seconds. The time every reading of the round has.</summary>
    public DateTime ReadAt { get; private set; }

    public ReadingRoundStatus Status { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Counts every change of the round or of a reading in it. A screen that shows an older number is out of date, so a
    /// decision made on it is refused.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>UTC. When the values were checked against the meters. Cleared by every change of a reading in a draft.</summary>
    public DateTime? CheckedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public string? CancelReason { get; private set; }

    public bool IsDraft => Status == ReadingRoundStatus.Draft;

    // Used by EF Core when it reads a round from the database.
    private ReadingRound()
    {
    }

    /// <exception cref="ArgumentException">A value is invalid (ParamName "ReadAt" or "Notes").</exception>
    public ReadingRound(int chargingFacilityId, DateTime readAt, string? notes, DateTime createdAt)
    {
        TextRules.EnsurePositiveId(chargingFacilityId, nameof(chargingFacilityId));
        TextRules.EnsureUtc(createdAt, nameof(createdAt));

        if (readAt.Kind != DateTimeKind.Utc || readAt < MeterReading.MinReadAt || readAt > createdAt)
        {
            throw new ArgumentException("ReadAt must be a UTC time that is not in the future.", nameof(ReadAt));
        }

        PublicId = Guid.NewGuid();
        ChargingFacilityId = chargingFacilityId;
        ReadAt = readAt;
        Notes = TextRules.NormalizeOptional(notes, MaxNotesLength, nameof(Notes));
        Status = ReadingRoundStatus.Draft;
        CreatedAt = createdAt;
        Revision = 1;
    }

    /// <summary>Called by a repository when the round is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The round already has an Id.");
        }

        Id = id;
    }

    /// <summary>A reading in the draft was registered, linked, corrected or deleted. The values must be checked again.</summary>
    /// <exception cref="ReadingRoundException">The round is not a draft.</exception>
    public void ReadingsChanged()
    {
        EnsureDraft();

        CheckedAt = null;
        Revision++;
    }

    /// <exception cref="ReadingRoundException">The round is not a draft.</exception>
    public void MarkChecked(DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        EnsureDraft();

        CheckedAt = now;
        Revision++;
    }

    /// <summary>Whether every expected reading is registered is decided by <see cref="ReadingRoundRules"/>.</summary>
    /// <exception cref="ReadingRoundException">The round is not a draft, or its values have not been checked.</exception>
    public void Complete(DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        EnsureDraft();

        if (CheckedAt == null)
        {
            throw new ReadingRoundException(ReadingRoundProblem.NotChecked);
        }

        Status = ReadingRoundStatus.Completed;
        CompletedAt = now;
        Revision++;
    }

    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="ReadingRoundException">The round is not a draft.</exception>
    public void Cancel(string reason, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        var normalized = TextRules.NormalizeRequired(reason, MaxReasonLength, "Reason");
        EnsureDraft();

        Status = ReadingRoundStatus.Cancelled;
        CancelReason = normalized;
        CancelledAt = now;
        CheckedAt = null;
        Revision++;
    }

    /// <summary>A reading of a finished round was corrected or deleted. The round keeps its status, but its number moves on.</summary>
    public void CorrectedAfterwards()
    {
        if (IsDraft)
        {
            throw new InvalidOperationException("A draft is changed with ReadingsChanged.");
        }

        Revision++;
    }

    private void EnsureDraft()
    {
        if (!IsDraft)
        {
            throw new ReadingRoundException(Status == ReadingRoundStatus.Completed
                ? ReadingRoundProblem.RoundCompleted
                : ReadingRoundProblem.RoundCancelled);
        }
    }
}

/// <summary>Where a reading in a round came from. It decides what happens to the reading if the round is cancelled.</summary>
public enum ReadingRoundLinkOrigin
{
    /// <summary>The round registered the reading. If the round is cancelled, the reading is deleted logically.</summary>
    CreatedByRound = 1,

    /// <summary>A reading that existed on its own was tied to the round on request. If the round is cancelled, it is released and stays as it was.</summary>
    LinkedLater = 2
}

/// <summary>
/// Ties an ordinary reading to a round. A reading belongs to at most one round at a time. The link is never removed: when a
/// round is cancelled, the links of readings that were linked later are released, so the history of the link stays.
/// </summary>
public class ReadingRoundReading
{
    public int Id { get; private set; }

    public int ReadingRoundId { get; private set; }

    public int ReadingId { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime LinkedAt { get; private set; }

    public ReadingRoundLinkOrigin Origin { get; private set; }

    /// <summary>UTC. Set when the round was cancelled and the reading went back to being an ordinary reading.</summary>
    public DateTime? ReleasedAt { get; private set; }

    public bool IsActive => ReleasedAt == null;

    private ReadingRoundReading()
    {
    }

    public ReadingRoundReading(int readingRoundId, int readingId, DateTime linkedAt, ReadingRoundLinkOrigin origin)
    {
        TextRules.EnsurePositiveId(readingRoundId, nameof(readingRoundId));
        TextRules.EnsurePositiveId(readingId, nameof(readingId));
        TextRules.EnsureUtc(linkedAt, nameof(linkedAt));
        if (!Enum.IsDefined(origin))
        {
            throw new ArgumentOutOfRangeException(nameof(origin));
        }

        ReadingRoundId = readingRoundId;
        ReadingId = readingId;
        LinkedAt = linkedAt;
        Origin = origin;
    }

    public void Release(DateTime releasedAt)
    {
        if (Origin != ReadingRoundLinkOrigin.LinkedLater || ReleasedAt != null)
        {
            throw new InvalidOperationException("Only a reading that was linked later is released, and only once.");
        }

        TextRules.EnsureUtc(releasedAt, nameof(releasedAt));
        ReleasedAt = releasedAt;
    }
}

/// <summary>A meter that was expected to be read in a round that is no longer a draft. Written once, when the round ends.</summary>
public class ReadingRoundMeter
{
    public int ReadingRoundId { get; private set; }

    public int MeterId { get; private set; }

    private ReadingRoundMeter()
    {
    }

    public ReadingRoundMeter(int readingRoundId, int meterId)
    {
        TextRules.EnsurePositiveId(readingRoundId, nameof(readingRoundId));
        TextRules.EnsurePositiveId(meterId, nameof(meterId));

        ReadingRoundId = readingRoundId;
        MeterId = meterId;
    }
}
