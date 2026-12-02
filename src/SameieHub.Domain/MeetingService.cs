namespace SameieHub.Domain;

/// <summary>
/// The use cases for meetings. Every change to the content of a meeting first calls <see cref="Meeting.MarkChanged"/>, which uses
/// <see cref="MeetingStatusRules"/> to refuse changes to an approved or cancelled meeting.
/// </summary>
public class MeetingService
{
    private readonly IMeetingRepository _meetings;
    private readonly IBoardCaseRepository _boardCases;
    private readonly TaskItemService _tasks;
    private readonly TimeProvider _timeProvider;

    public MeetingService(IMeetingRepository meetings, IBoardCaseRepository boardCases, TaskItemService tasks, TimeProvider timeProvider)
    {
        _meetings = meetings;
        _boardCases = boardCases;
        _tasks = tasks;
        _timeProvider = timeProvider;
    }

    public async Task<Meeting> RegisterAsync(MeetingDetails details)
    {
        var meeting = new Meeting(details, GetUtcNow());

        await _meetings.AddAsync(meeting);

        return meeting;
    }

    public Task<Meeting?> GetByIdAsync(int id)
    {
        return _meetings.GetByIdAsync(id);
    }

    public Task<IReadOnlyList<Meeting>> GetAllAsync()
    {
        return _meetings.GetAllAsync();
    }

    public async Task<MeetingContent?> GetContentAsync(int meetingId)
    {
        var meeting = await _meetings.GetByIdAsync(meetingId);
        if (meeting == null)
        {
            return null;
        }

        var items = await _meetings.GetAgendaItemsAsync(meetingId);
        var attendees = await _meetings.GetAttendeesAsync(meetingId);
        var decisions = await _meetings.GetDecisionsAsync(meetingId);
        var versions = await _meetings.GetMinutesVersionsAsync(meetingId);
        var followUps = await _meetings.GetFollowUpsAsync(meetingId);

        return new MeetingContent(meeting, items, attendees, decisions, versions, followUps);
    }

    public DateOnly GetToday()
    {
        return NorwegianTime.DateOf(_timeProvider.GetUtcNow());
    }

    /// <exception cref="InvalidOperationException">The meeting is approved or cancelled.</exception>
    public async Task UpdateDetailsAsync(int meetingId, MeetingDetails details)
    {
        var meeting = await GetExistingMeetingAsync(meetingId);

        meeting.UpdateDetails(details, GetUtcNow());

        await _meetings.UpdateAsync(meeting);
    }

    public async Task UpdateMinutesAsync(int meetingId, string? minutes)
    {
        var meeting = await GetExistingMeetingAsync(meetingId);

        meeting.UpdateMinutes(minutes, GetUtcNow());

        await _meetings.UpdateAsync(meeting);
    }

    /// <summary>Approving also stores a minutes version with everything the meeting contains at that moment.</summary>
    /// <exception cref="InvalidOperationException">The change is not allowed by <see cref="MeetingStatusRules"/>.</exception>
    public async Task ChangeStatusAsync(int meetingId, MeetingStatus newStatus)
    {
        var meeting = await GetExistingMeetingAsync(meetingId);
        if (meeting.Status == newStatus)
        {
            return;
        }

        var now = GetUtcNow();
        meeting.ChangeStatus(newStatus, now);

        if (newStatus == MeetingStatus.Approved)
        {
            var version = await CreateMinutesVersionAsync(meeting, now);
            await _meetings.ApproveAsync(meeting, version);
        }
        else
        {
            await _meetings.UpdateAsync(meeting);
        }
    }

    /// <summary>Only a planned or cancelled meeting that has never been approved can be deleted.</summary>
    /// <exception cref="InvalidOperationException">The meeting has been held or approved.</exception>
    public async Task DeleteAsync(int meetingId)
    {
        var meeting = await GetExistingMeetingAsync(meetingId);
        var versions = await _meetings.GetMinutesVersionsAsync(meetingId);

        if (meeting.Status is not (MeetingStatus.Planned or MeetingStatus.Cancelled) || versions.Count > 0)
        {
            throw new InvalidOperationException("Only a planned or cancelled meeting that has never been approved can be deleted.");
        }

        await _meetings.DeleteAsync(meetingId);
    }

    public async Task<AgendaItem> AddAgendaItemAsync(int meetingId, AgendaItemDetails details)
    {
        await EnsureBoardCaseExistsAsync(details.BoardCaseId, nameof(details.BoardCaseId));
        var meeting = await GetExistingMeetingAsync(meetingId);
        var items = await _meetings.GetAgendaItemsAsync(meetingId);
        var position = items.Count == 0 ? 1 : items.Max(item => item.Position) + 1;

        meeting.MarkChanged(GetUtcNow());
        var added = new AgendaItem(meetingId, position, details);
        await _meetings.AddAgendaItemAsync(meeting, added);

        return added;
    }

    public async Task UpdateAgendaItemAsync(int agendaItemId, AgendaItemDetails details)
    {
        var item = await GetExistingAgendaItemAsync(agendaItemId);
        if (details.BoardCaseId != item.BoardCaseId)
        {
            await EnsureBoardCaseExistsAsync(details.BoardCaseId, nameof(details.BoardCaseId));
        }

        var meeting = await GetExistingMeetingAsync(item.MeetingId);
        meeting.MarkChanged(GetUtcNow());
        item.Update(details);

        await _meetings.UpdateAgendaItemsAsync(meeting, [item]);
    }

    /// <summary>Moves the item one place up or down the agenda. At the top or bottom nothing happens.</summary>
    public async Task MoveAgendaItemAsync(int agendaItemId, bool up)
    {
        var item = await GetExistingAgendaItemAsync(agendaItemId);
        var meeting = await GetExistingMeetingAsync(item.MeetingId);
        meeting.MarkChanged(GetUtcNow());
        var items = (await _meetings.GetAgendaItemsAsync(item.MeetingId)).ToList();
        var index = items.FindIndex(other => other.Id == agendaItemId);
        var neighbourIndex = up ? index - 1 : index + 1;
        if (neighbourIndex < 0 || neighbourIndex >= items.Count)
        {
            return;
        }

        var moved = items[index];
        var neighbour = items[neighbourIndex];
        var movedPosition = moved.Position;
        moved.MoveTo(neighbour.Position);
        neighbour.MoveTo(movedPosition);

        await _meetings.UpdateAgendaItemsAsync(meeting, [moved, neighbour]);
    }

    /// <summary>Removes the item and its decisions. The remaining items are numbered 1, 2, 3 again.</summary>
    public async Task RemoveAgendaItemAsync(int agendaItemId)
    {
        var item = await GetExistingAgendaItemAsync(agendaItemId);
        var meeting = await GetExistingMeetingAsync(item.MeetingId);
        var items = await _meetings.GetAgendaItemsAsync(item.MeetingId);

        meeting.MarkChanged(GetUtcNow());
        var remaining = items.Where(other => other.Id != agendaItemId).ToList();
        for (var index = 0; index < remaining.Count; index++)
        {
            remaining[index].MoveTo(index + 1);
        }

        await _meetings.RemoveAgendaItemAsync(meeting, agendaItemId, remaining);
    }

    public async Task<MeetingAttendee> AddAttendeeAsync(int meetingId, MeetingAttendeeDetails details)
    {
        var meeting = await GetExistingMeetingAsync(meetingId);

        meeting.MarkChanged(GetUtcNow());
        var attendee = new MeetingAttendee(meetingId, details);
        await _meetings.AddAttendeeAsync(meeting, attendee);

        return attendee;
    }

    public async Task UpdateAttendeeAsync(int attendeeId, MeetingAttendeeDetails details)
    {
        var attendee = await _meetings.GetAttendeeAsync(attendeeId)
            ?? throw new KeyNotFoundException($"Attendee {attendeeId} was not found.");
        var meeting = await GetExistingMeetingAsync(attendee.MeetingId);

        meeting.MarkChanged(GetUtcNow());
        attendee.Update(details);

        await _meetings.UpdateAttendeeAsync(meeting, attendee);
    }

    public async Task RemoveAttendeeAsync(int attendeeId)
    {
        var attendee = await _meetings.GetAttendeeAsync(attendeeId)
            ?? throw new KeyNotFoundException($"Attendee {attendeeId} was not found.");
        var meeting = await GetExistingMeetingAsync(attendee.MeetingId);

        meeting.MarkChanged(GetUtcNow());

        await _meetings.RemoveAttendeeAsync(meeting, attendeeId);
    }

    public async Task<MeetingDecision> AddDecisionAsync(int agendaItemId, MeetingDecisionDetails details)
    {
        await EnsureBoardCaseExistsAsync(details.BoardCaseId, nameof(details.BoardCaseId));
        var item = await GetExistingAgendaItemAsync(agendaItemId);
        var meeting = await GetExistingMeetingAsync(item.MeetingId);

        meeting.MarkChanged(GetUtcNow());
        var decision = new MeetingDecision(agendaItemId, details);
        await _meetings.AddDecisionAsync(meeting, decision);

        return decision;
    }

    public async Task UpdateDecisionAsync(int decisionId, MeetingDecisionDetails details)
    {
        var decision = await GetExistingDecisionAsync(decisionId);
        if (details.BoardCaseId != decision.BoardCaseId)
        {
            await EnsureBoardCaseExistsAsync(details.BoardCaseId, nameof(details.BoardCaseId));
        }

        var meeting = await GetMeetingOfAsync(decision);
        meeting.MarkChanged(GetUtcNow());
        decision.Update(details);

        await _meetings.UpdateDecisionAsync(meeting, decision);
    }

    public async Task RemoveDecisionAsync(int decisionId)
    {
        var decision = await GetExistingDecisionAsync(decisionId);
        var meeting = await GetMeetingOfAsync(decision);

        meeting.MarkChanged(GetUtcNow());

        await _meetings.RemoveDecisionAsync(meeting, decisionId);
    }

    /// <summary>
    /// Creates a task that follows up an adopted decision of a meeting that has been held or approved. The meeting itself is
    /// not changed, so this is also possible after approval.
    /// </summary>
    /// <exception cref="InvalidOperationException">The meeting has not been held, or the decision is not adopted.</exception>
    public async Task<TaskItem> CreateFollowUpAsync(int decisionId, TaskItemDetails details)
    {
        var decision = await GetExistingDecisionAsync(decisionId);
        var meeting = await GetMeetingOfAsync(decision);

        if (meeting.Status is not (MeetingStatus.Held or MeetingStatus.Approved) || decision.Result != DecisionResult.Adopted)
        {
            throw new InvalidOperationException("A follow-up needs an adopted decision in a meeting that has been held.");
        }

        var task = await _tasks.RegisterAsync(details with { BoardCaseId = details.BoardCaseId ?? decision.BoardCaseId });
        await _meetings.AddFollowUpAsync(new DecisionFollowUp(decision.Id, task.Id));

        return task;
    }

    /// <summary>The meetings where the case has been on the agenda or in a decision, newest first.</summary>
    public async Task<IReadOnlyList<BoardCaseMeeting>> GetForBoardCaseAsync(int boardCaseId)
    {
        var items = await _meetings.GetAgendaItemsForBoardCaseAsync(boardCaseId);
        var decisions = await _meetings.GetDecisionsForBoardCaseAsync(boardCaseId);

        var meetingIds = items.Select(item => item.MeetingId).ToHashSet();
        var decisionsByMeeting = new Dictionary<int, List<MeetingDecision>>();
        foreach (var decision in decisions)
        {
            var item = await GetExistingAgendaItemAsync(decision.AgendaItemId);
            meetingIds.Add(item.MeetingId);
            if (!decisionsByMeeting.TryGetValue(item.MeetingId, out var list))
            {
                list = [];
                decisionsByMeeting[item.MeetingId] = list;
            }

            list.Add(decision);
        }

        var result = new List<BoardCaseMeeting>();
        foreach (var meetingId in meetingIds)
        {
            var meeting = await GetExistingMeetingAsync(meetingId);
            result.Add(new BoardCaseMeeting(meeting, decisionsByMeeting.GetValueOrDefault(meetingId) ?? []));
        }

        return result.OrderByDescending(entry => entry.Meeting.Date).ThenByDescending(entry => entry.Meeting.Id).ToList();
    }

    private async Task<MeetingMinutesVersion> CreateMinutesVersionAsync(Meeting meeting, DateTime approvedAt)
    {
        var items = await _meetings.GetAgendaItemsAsync(meeting.Id);
        var attendees = await _meetings.GetAttendeesAsync(meeting.Id);
        var decisions = await _meetings.GetDecisionsAsync(meeting.Id);
        var versions = await _meetings.GetMinutesVersionsAsync(meeting.Id);
        var titles = (await _boardCases.GetAllAsync()).ToDictionary(boardCase => boardCase.Id, boardCase => boardCase.Title);

        var number = versions.Count == 0 ? 1 : versions.Max(version => version.VersionNumber) + 1;
        var snapshot = MeetingSnapshot.Create(meeting, items, attendees, decisions, titles);

        return new MeetingMinutesVersion(meeting.Id, number, approvedAt, snapshot.ToJson());
    }

    private async Task EnsureBoardCaseExistsAsync(int? boardCaseId, string fieldName)
    {
        if (boardCaseId != null && await _boardCases.GetByIdAsync(boardCaseId.Value) == null)
        {
            throw new ArgumentException("The board case does not exist.", fieldName);
        }
    }

    private async Task<Meeting> GetExistingMeetingAsync(int meetingId)
    {
        return await _meetings.GetByIdAsync(meetingId) ?? throw new KeyNotFoundException($"Meeting {meetingId} was not found.");
    }

    private async Task<AgendaItem> GetExistingAgendaItemAsync(int agendaItemId)
    {
        return await _meetings.GetAgendaItemAsync(agendaItemId) ?? throw new KeyNotFoundException($"Agenda item {agendaItemId} was not found.");
    }

    private async Task<MeetingDecision> GetExistingDecisionAsync(int decisionId)
    {
        return await _meetings.GetDecisionAsync(decisionId) ?? throw new KeyNotFoundException($"Decision {decisionId} was not found.");
    }

    private async Task<Meeting> GetMeetingOfAsync(MeetingDecision decision)
    {
        var item = await GetExistingAgendaItemAsync(decision.AgendaItemId);

        return await GetExistingMeetingAsync(item.MeetingId);
    }

    private DateTime GetUtcNow()
    {
        return _timeProvider.GetUtcNow().UtcDateTime;
    }
}
