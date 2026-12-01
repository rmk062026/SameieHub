namespace SameieHub.Domain;

/// <summary>
/// A board meeting or owners' meeting. Every change goes through <see cref="MeetingStatusRules"/>, so an approved or cancelled meeting
/// cannot be changed until its status allows it.
/// </summary>
public class Meeting
{
    public const int MaxTitleLength = 200;
    public const int MaxLocationLength = 200;
    public const int MaxMinutesLength = 8000;
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public int Id { get; private set; }

    public MeetingType Type { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public DateOnly Date { get; private set; }

    public TimeOnly? StartTime { get; private set; }

    public string? Location { get; private set; }

    public MeetingStatus Status { get; private set; } = MeetingStatus.Planned;

    /// <summary>The summary minutes of the whole meeting. Each agenda item has its own minutes as well.</summary>
    public string? Minutes { get; private set; }

    /// <summary>Always a UTC time.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Always a UTC time. Also moves when the agenda, the attendees or a decision changes.</summary>
    public DateTime UpdatedAt { get; private set; }

    public bool CanBeEdited => MeetingStatusRules.CanEdit(Status);

    // Used by EF Core when it reads a meeting from the database.
    private Meeting()
    {
    }

    /// <exception cref="ArgumentException">A value is invalid. <see cref="ArgumentException.ParamName"/> names the property.</exception>
    public Meeting(MeetingDetails details, DateTime createdAt)
    {
        TextRules.EnsureUtc(createdAt, nameof(createdAt));

        Apply(details);
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    /// <summary>Called by a repository when the meeting is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        if (Id != 0)
        {
            throw new InvalidOperationException($"Meeting already has Id {Id}.");
        }

        Id = id;
    }

    /// <exception cref="InvalidOperationException">The meeting is approved or cancelled.</exception>
    /// <exception cref="ArgumentException">A value is invalid. Nothing is changed.</exception>
    public void UpdateDetails(MeetingDetails details, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        MeetingStatusRules.EnsureCanEdit(Status);

        Apply(details);
        UpdatedAt = now;
    }

    /// <exception cref="InvalidOperationException">The meeting is approved or cancelled.</exception>
    public void UpdateMinutes(string? minutes, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        MeetingStatusRules.EnsureCanEdit(Status);

        Minutes = TextRules.NormalizeOptional(minutes, MaxMinutesLength, nameof(Minutes));
        UpdatedAt = now;
    }

    /// <summary>
    /// Records that the agenda, the attendees or a decision of the meeting is about to change. This is where a locked
    /// meeting stops such a change.
    /// </summary>
    /// <exception cref="InvalidOperationException">The meeting is approved or cancelled.</exception>
    public void MarkChanged(DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        MeetingStatusRules.EnsureCanEdit(Status);

        UpdatedAt = now;
    }

    /// <summary>Changing to the same status does nothing.</summary>
    /// <exception cref="InvalidOperationException">The change is not allowed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The status is not a defined value.</exception>
    public void ChangeStatus(MeetingStatus newStatus, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));

        if (newStatus == Status)
        {
            return;
        }

        MeetingStatusRules.EnsureCanChange(Status, newStatus);

        Status = newStatus;
        UpdatedAt = now;
    }

    public MeetingDetails ToDetails()
    {
        return new MeetingDetails
        {
            Title = Title,
            Type = Type,
            Date = Date,
            StartTime = StartTime,
            Location = Location
        };
    }

    // Everything is validated before anything is assigned, so a meeting is never half changed.
    private void Apply(MeetingDetails details)
    {
        var title = TextRules.NormalizeRequired(details.Title, MaxTitleLength, nameof(details.Title));
        var location = TextRules.NormalizeOptional(details.Location, MaxLocationLength, nameof(details.Location));
        if (!Enum.IsDefined(details.Type))
        {
            throw new ArgumentOutOfRangeException(nameof(details.Type), "Type is not valid.");
        }

        if (details.Date < MinDate || details.Date > MaxDate)
        {
            throw new ArgumentOutOfRangeException(nameof(details.Date), $"Date must be between {MinDate} and {MaxDate}.");
        }

        Title = title;
        Type = details.Type;
        Date = details.Date;
        StartTime = details.StartTime;
        Location = location;
    }
}
