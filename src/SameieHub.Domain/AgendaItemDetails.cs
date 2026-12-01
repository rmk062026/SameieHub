namespace SameieHub.Domain;

public record AgendaItemDetails
{
    public required string Title { get; init; }

    public string? Description { get; init; }

    public AgendaItemStatus Status { get; init; } = AgendaItemStatus.NotHandled;

    public string? Minutes { get; init; }

    /// <summary>Optional link to the board case the item is about.</summary>
    public int? BoardCaseId { get; init; }
}
