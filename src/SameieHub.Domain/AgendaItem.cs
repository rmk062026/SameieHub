namespace SameieHub.Domain;

/// <summary>One item on the agenda of a meeting. Changes are made through <see cref="MeetingService"/>, which respects the lock of the meeting.</summary>
public class AgendaItem
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;
    public const int MaxMinutesLength = 4000;

    public int Id { get; private set; }

    public int MeetingId { get; private set; }

    /// <summary>The order on the agenda, starting at 1.</summary>
    public int Position { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public AgendaItemStatus Status { get; private set; }

    public string? Minutes { get; private set; }

    public int? BoardCaseId { get; private set; }

    private AgendaItem()
    {
    }

    public AgendaItem(int meetingId, int position, AgendaItemDetails details)
    {
        TextRules.EnsurePositiveId(meetingId, nameof(meetingId));

        MeetingId = meetingId;
        MoveTo(position);
        Update(details);
    }

    public void AssignId(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        if (Id != 0)
        {
            throw new InvalidOperationException($"Agenda item already has Id {Id}.");
        }

        Id = id;
    }

    public void MoveTo(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(position, nameof(position));

        Position = position;
    }

    public void Update(AgendaItemDetails details)
    {
        var title = TextRules.NormalizeRequired(details.Title, MaxTitleLength, nameof(details.Title));
        var description = TextRules.NormalizeOptional(details.Description, MaxDescriptionLength, nameof(details.Description));
        var minutes = TextRules.NormalizeOptional(details.Minutes, MaxMinutesLength, nameof(details.Minutes));
        if (!Enum.IsDefined(details.Status))
        {
            throw new ArgumentOutOfRangeException(nameof(details.Status), "Status is not valid.");
        }

        if (details.BoardCaseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(details.BoardCaseId), "BoardCaseId must be positive.");
        }

        Title = title;
        Description = description;
        Status = details.Status;
        Minutes = minutes;
        BoardCaseId = details.BoardCaseId;
    }

    public AgendaItemDetails ToDetails()
    {
        return new AgendaItemDetails
        {
            Title = Title,
            Description = Description,
            Status = Status,
            Minutes = Minutes,
            BoardCaseId = BoardCaseId
        };
    }
}
