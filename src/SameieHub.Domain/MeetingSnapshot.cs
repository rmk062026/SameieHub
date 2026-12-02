using System.Text.Json;

namespace SameieHub.Domain;

/// <summary>
/// What a meeting contained at the moment it was approved. It holds its own copy of every text, so later changes to the meeting
/// or to a board case do not change what was approved.
/// </summary>
public record MeetingSnapshot(
    MeetingType Type,
    string Title,
    DateOnly Date,
    TimeOnly? StartTime,
    string? Location,
    string? Minutes,
    IReadOnlyList<AttendeeSnapshot> Attendees,
    IReadOnlyList<AgendaItemSnapshot> AgendaItems)
{
    public static MeetingSnapshot Create(
        Meeting meeting,
        IEnumerable<AgendaItem> agendaItems,
        IEnumerable<MeetingAttendee> attendees,
        IEnumerable<MeetingDecision> decisions,
        IReadOnlyDictionary<int, string> boardCaseTitles)
    {
        var allDecisions = decisions.OrderBy(decision => decision.Id).ToList();
        var items = new List<AgendaItemSnapshot>();
        foreach (var item in agendaItems.OrderBy(item => item.Position).ThenBy(item => item.Id))
        {
            var itemDecisions = new List<DecisionSnapshot>();
            foreach (var decision in allDecisions.Where(decision => decision.AgendaItemId == item.Id))
            {
                itemDecisions.Add(new DecisionSnapshot(
                    decision.Proposal,
                    decision.Result,
                    decision.VotesFor,
                    decision.VotesAgainst,
                    decision.VotesAbstained,
                    TitleOf(decision.BoardCaseId, boardCaseTitles)));
            }

            items.Add(new AgendaItemSnapshot(item.Title, item.Description, item.Status, item.Minutes, TitleOf(item.BoardCaseId, boardCaseTitles), itemDecisions));
        }

        var people = attendees
            .OrderBy(attendee => attendee.Id)
            .Select(attendee => new AttendeeSnapshot(attendee.Name, attendee.Role, attendee.Attendance, attendee.HasVotingRight))
            .ToList();

        return new MeetingSnapshot(meeting.Type, meeting.Title, meeting.Date, meeting.StartTime, meeting.Location, meeting.Minutes, people, items);
    }

    public string ToJson()
    {
        return JsonSerializer.Serialize(this);
    }

    public static MeetingSnapshot FromJson(string json)
    {
        return JsonSerializer.Deserialize<MeetingSnapshot>(json)
            ?? throw new InvalidOperationException("The stored minutes version is empty.");
    }

    private static string? TitleOf(int? boardCaseId, IReadOnlyDictionary<int, string> boardCaseTitles)
    {
        return boardCaseId != null && boardCaseTitles.TryGetValue(boardCaseId.Value, out var title) ? title : null;
    }
}

public record AttendeeSnapshot(string Name, string? Role, AttendanceStatus Attendance, bool HasVotingRight);

public record AgendaItemSnapshot(
    string Title,
    string? Description,
    AgendaItemStatus Status,
    string? Minutes,
    string? BoardCaseTitle,
    IReadOnlyList<DecisionSnapshot> Decisions);

public record DecisionSnapshot(
    string Proposal,
    DecisionResult Result,
    int? VotesFor,
    int? VotesAgainst,
    int? VotesAbstained,
    string? BoardCaseTitle);
