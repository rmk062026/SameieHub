namespace SameieHub.Domain;

/// <summary>
/// A proposal or decision on an agenda item. It is separate from the decision text of a board case: neither changes the other.
/// </summary>
public class MeetingDecision
{
    public const int MaxProposalLength = 4000;

    public int Id { get; private set; }

    public int AgendaItemId { get; private set; }

    public string Proposal { get; private set; } = string.Empty;

    public DecisionResult Result { get; private set; }

    public int? VotesFor { get; private set; }

    public int? VotesAgainst { get; private set; }

    public int? VotesAbstained { get; private set; }

    public int? BoardCaseId { get; private set; }

    private MeetingDecision()
    {
    }

    public MeetingDecision(int agendaItemId, MeetingDecisionDetails details)
    {
        TextRules.EnsurePositiveId(agendaItemId, nameof(agendaItemId));

        AgendaItemId = agendaItemId;
        Update(details);
    }

    public void AssignId(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        if (Id != 0)
        {
            throw new InvalidOperationException($"Decision already has Id {Id}.");
        }

        Id = id;
    }

    public void Update(MeetingDecisionDetails details)
    {
        var proposal = TextRules.NormalizeRequired(details.Proposal, MaxProposalLength, nameof(details.Proposal));
        if (!Enum.IsDefined(details.Result))
        {
            throw new ArgumentOutOfRangeException(nameof(details.Result), "Result is not valid.");
        }

        EnsureNotNegative(details.VotesFor, nameof(details.VotesFor));
        EnsureNotNegative(details.VotesAgainst, nameof(details.VotesAgainst));
        EnsureNotNegative(details.VotesAbstained, nameof(details.VotesAbstained));
        if (details.BoardCaseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(details.BoardCaseId), "BoardCaseId must be positive.");
        }

        Proposal = proposal;
        Result = details.Result;
        VotesFor = details.VotesFor;
        VotesAgainst = details.VotesAgainst;
        VotesAbstained = details.VotesAbstained;
        BoardCaseId = details.BoardCaseId;
    }

    public MeetingDecisionDetails ToDetails()
    {
        return new MeetingDecisionDetails
        {
            Proposal = Proposal,
            Result = Result,
            VotesFor = VotesFor,
            VotesAgainst = VotesAgainst,
            VotesAbstained = VotesAbstained,
            BoardCaseId = BoardCaseId
        };
    }

    private static void EnsureNotNegative(int? votes, string fieldName)
    {
        if (votes < 0)
        {
            throw new ArgumentOutOfRangeException(fieldName, "Votes cannot be negative.");
        }
    }
}
