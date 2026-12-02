namespace SameieHub.Domain;

/// <summary>A proposal and, when it has been handled, the result and the votes.</summary>
public record MeetingDecisionDetails
{
    public required string Proposal { get; init; }

    public DecisionResult Result { get; init; } = DecisionResult.NotDecided;

    public int? VotesFor { get; init; }

    public int? VotesAgainst { get; init; }

    public int? VotesAbstained { get; init; }

    /// <summary>Optional. A decision can stand on its own or concern a board case.</summary>
    public int? BoardCaseId { get; init; }
}
