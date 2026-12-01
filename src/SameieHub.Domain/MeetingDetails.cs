namespace SameieHub.Domain;

/// <summary>The editable information about a meeting. Status and minutes are changed with their own methods on <see cref="Meeting"/>.</summary>
public record MeetingDetails
{
    public required string Title { get; init; }

    public MeetingType Type { get; init; } = MeetingType.BoardMeeting;

    public required DateOnly Date { get; init; }

    /// <summary>Norwegian clock time, as written in the notice of the meeting.</summary>
    public TimeOnly? StartTime { get; init; }

    public string? Location { get; init; }
}
