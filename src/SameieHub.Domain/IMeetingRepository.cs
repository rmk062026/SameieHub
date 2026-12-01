namespace SameieHub.Domain;

/// <summary>
/// Storage of meetings and everything that belongs to them. The methods that change a part also take the meeting, so its
/// <see cref="Meeting.UpdatedAt"/> is saved together with the change.
/// </summary>
public interface IMeetingRepository
{
    /// <summary>When the task completes, <see cref="Meeting.Id"/> has been assigned.</summary>
    Task AddAsync(Meeting meeting);

    Task<Meeting?> GetByIdAsync(int id);

    Task<IReadOnlyList<Meeting>> GetAllAsync();

    Task UpdateAsync(Meeting meeting);

    /// <summary>Saves the new status and the minutes version together: either both or neither.</summary>
    Task ApproveAsync(Meeting meeting, MeetingMinutesVersion version);

    /// <summary>Deletes the meeting with its agenda, attendees and decisions, all together. Tasks are never deleted.</summary>
    Task DeleteAsync(int meetingId);

    Task<IReadOnlyList<MeetingMinutesVersion>> GetMinutesVersionsAsync(int meetingId);

    Task<IReadOnlyList<AgendaItem>> GetAgendaItemsAsync(int meetingId);

    Task<AgendaItem?> GetAgendaItemAsync(int agendaItemId);

    Task AddAgendaItemAsync(Meeting meeting, AgendaItem item);

    Task UpdateAgendaItemsAsync(Meeting meeting, IReadOnlyList<AgendaItem> items);

    /// <summary>Removes the item and its decisions, and saves the new positions of the other items.</summary>
    Task RemoveAgendaItemAsync(Meeting meeting, int agendaItemId, IReadOnlyList<AgendaItem> remainingItems);

    Task<IReadOnlyList<MeetingAttendee>> GetAttendeesAsync(int meetingId);

    Task<MeetingAttendee?> GetAttendeeAsync(int attendeeId);

    Task AddAttendeeAsync(Meeting meeting, MeetingAttendee attendee);

    Task UpdateAttendeeAsync(Meeting meeting, MeetingAttendee attendee);

    Task RemoveAttendeeAsync(Meeting meeting, int attendeeId);

    Task<IReadOnlyList<MeetingDecision>> GetDecisionsAsync(int meetingId);

    Task<MeetingDecision?> GetDecisionAsync(int decisionId);

    Task AddDecisionAsync(Meeting meeting, MeetingDecision decision);

    Task UpdateDecisionAsync(Meeting meeting, MeetingDecision decision);

    Task RemoveDecisionAsync(Meeting meeting, int decisionId);

    Task<IReadOnlyList<DecisionFollowUp>> GetFollowUpsAsync(int meetingId);

    Task AddFollowUpAsync(DecisionFollowUp followUp);

    /// <summary>Agenda items and decisions in any meeting that refer to the board case.</summary>
    Task<IReadOnlyList<AgendaItem>> GetAgendaItemsForBoardCaseAsync(int boardCaseId);

    Task<IReadOnlyList<MeetingDecision>> GetDecisionsForBoardCaseAsync(int boardCaseId);
}
