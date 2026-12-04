namespace SameieHub.Domain;

/// <summary>
/// States that an identifier used by another source, for example the meter id in the phone app, meant one physical meter
/// in a period. The period includes <see cref="ValidFrom"/> and ends just before <see cref="ValidTo"/>. When a meter is
/// replaced, the same external id can therefore mean the old meter before the replacement and the new one from it.
/// </summary>
public class MeterExternalId
{
    public const int MaxSourceLength = 50;
    public const int MaxReasonLength = 500;

    public int Id { get; private set; }

    /// <summary>Where the identifier comes from, for example "Ladeavlesning".</summary>
    public string Source { get; private set; } = string.Empty;

    public Guid ExternalId { get; private set; }

    public int MeterId { get; private set; }

    /// <summary>UTC. The first time the link is valid.</summary>
    public DateTime ValidFrom { get; private set; }

    /// <summary>UTC. The link is valid before this time. Null while it has no end.</summary>
    public DateTime? ValidTo { get; private set; }

    /// <summary>UTC. When the link was registered in SameieHub.</summary>
    public DateTime LinkedAt { get; private set; }

    /// <summary>UTC. Set when a link that was registered wrongly is removed. The row is kept.</summary>
    public DateTime? RemovedAt { get; private set; }

    public string? RemovalReason { get; private set; }

    public bool IsRemoved => RemovedAt != null;

    // Used by EF Core when it reads a link from the database.
    private MeterExternalId()
    {
    }

    /// <exception cref="ArgumentException">A value is invalid (ParamName "Source", "ExternalId", "ValidFrom" or "ValidTo").</exception>
    public MeterExternalId(int meterId, string source, Guid externalId, DateTime validFrom, DateTime? validTo, DateTime linkedAt)
    {
        TextRules.EnsurePositiveId(meterId, nameof(meterId));
        TextRules.EnsureUtc(linkedAt, nameof(linkedAt));
        TextRules.EnsureUtc(validFrom, nameof(ValidFrom));

        if (externalId == Guid.Empty)
        {
            throw new ArgumentException("The external id is missing.", nameof(ExternalId));
        }

        if (validFrom < MeterReading.MinReadAt)
        {
            throw new ArgumentException($"ValidFrom cannot be before {MeterReading.MinReadAt:yyyy-MM-dd}.", nameof(ValidFrom));
        }

        MeterId = meterId;
        Source = TextRules.NormalizeRequired(source, MaxSourceLength, nameof(Source));
        ExternalId = externalId;
        ValidFrom = validFrom;
        ChangeEnd(validTo);
        LinkedAt = linkedAt;
    }

    /// <summary>Sets or clears the end of the period.</summary>
    /// <exception cref="ArgumentException">The end is not after the start (ParamName "ValidTo").</exception>
    /// <exception cref="InvalidOperationException">The link is removed.</exception>
    public void ChangeEnd(DateTime? validTo)
    {
        EnsureNotRemoved();

        if (validTo != null)
        {
            TextRules.EnsureUtc(validTo.Value, nameof(ValidTo));
            if (validTo <= ValidFrom)
            {
                throw new ArgumentException("A link must end after it starts.", nameof(ValidTo));
            }
        }

        ValidTo = validTo;
    }

    /// <summary>Removes a link that was registered wrongly. It no longer counts, but is kept with the reason.</summary>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="InvalidOperationException">The link is already removed.</exception>
    public void Remove(string reason, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        EnsureNotRemoved();

        RemovalReason = TextRules.NormalizeRequired(reason, MaxReasonLength, "Reason");
        RemovedAt = now;
    }

    public bool IsValidAt(DateTime time)
    {
        return !IsRemoved && time >= ValidFrom && (ValidTo == null || time < ValidTo);
    }

    /// <summary>True when the two periods have a time in common. A removed link overlaps nothing.</summary>
    public bool Overlaps(MeterExternalId other)
    {
        return !IsRemoved && !other.IsRemoved && OverlapsPeriod(other.ValidFrom, other.ValidTo, ValidTo);
    }

    /// <summary>The overlap rule with another end than the stored one, to check a change before it is made.</summary>
    internal bool OverlapsPeriod(DateTime otherFrom, DateTime? otherTo, DateTime? ownTo)
    {
        return (otherTo == null || ValidFrom < otherTo) && (ownTo == null || otherFrom < ownTo);
    }

    public bool HasSource(string source)
    {
        return string.Equals(Source, source, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Called by a repository when the link is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The link already has an Id.");
        }

        Id = id;
    }

    private void EnsureNotRemoved()
    {
        if (IsRemoved)
        {
            throw new InvalidOperationException("The link is removed.");
        }
    }
}
