namespace SameieHub.Domain;

/// <summary>A meeting with everything that belongs to it, as one page shows it.</summary>
public record MeetingContent(
    Meeting Meeting,
    IReadOnlyList<AgendaItem> AgendaItems,
    IReadOnlyList<MeetingAttendee> Attendees,
    IReadOnlyList<MeetingDecision> Decisions,
    IReadOnlyList<MeetingMinutesVersion> MinutesVersions,
    IReadOnlyList<DecisionFollowUp> FollowUps);

/// <summary>A meeting where a board case has been on the agenda or in a decision, with those decisions.</summary>
public record BoardCaseMeeting(Meeting Meeting, IReadOnlyList<MeetingDecision> Decisions);
