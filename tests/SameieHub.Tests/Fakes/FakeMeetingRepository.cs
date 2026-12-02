using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

/// <summary>Keeps meetings in memory. Like the database, it keeps the agenda ordered by position.</summary>
public class FakeMeetingRepository : IMeetingRepository
{
    private readonly Dictionary<int, Meeting> _meetings = [];
    private readonly Dictionary<int, AgendaItem> _items = [];
    private readonly Dictionary<int, MeetingAttendee> _attendees = [];
    private readonly Dictionary<int, MeetingDecision> _decisions = [];
    private readonly List<MeetingMinutesVersion> _versions = [];
    private readonly List<DecisionFollowUp> _followUps = [];
    private int _nextId = 1;

    /// <summary>Simulates that the database is unavailable.</summary>
    public bool IsFailing { get; set; }

    public Task AddAsync(Meeting meeting)
    {
        ThrowIfFailing();
        meeting.AssignId(_nextId++);
        _meetings[meeting.Id] = meeting;

        return Task.CompletedTask;
    }

    public Task<Meeting?> GetByIdAsync(int id)
    {
        ThrowIfFailing();

        return Task.FromResult(_meetings.GetValueOrDefault(id));
    }

    public Task<IReadOnlyList<Meeting>> GetAllAsync()
    {
        ThrowIfFailing();

        return List(_meetings.Values.OrderBy(meeting => meeting.Id));
    }

    public Task UpdateAsync(Meeting meeting) => Save();

    public Task ApproveAsync(Meeting meeting, MeetingMinutesVersion version)
    {
        ThrowIfFailing();
        version.AssignId(_nextId++);
        _versions.Add(version);

        return Task.CompletedTask;
    }

    public Task DeleteAsync(int meetingId)
    {
        ThrowIfFailing();
        foreach (var item in _items.Values.Where(item => item.MeetingId == meetingId).ToList())
        {
            RemoveItem(item.Id);
        }

        foreach (var attendee in _attendees.Values.Where(attendee => attendee.MeetingId == meetingId).ToList())
        {
            _attendees.Remove(attendee.Id);
        }

        _meetings.Remove(meetingId);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MeetingMinutesVersion>> GetMinutesVersionsAsync(int meetingId) =>
        List(_versions.Where(version => version.MeetingId == meetingId).OrderBy(version => version.VersionNumber));

    public Task<IReadOnlyList<AgendaItem>> GetAgendaItemsAsync(int meetingId) =>
        List(_items.Values.Where(item => item.MeetingId == meetingId).OrderBy(item => item.Position).ThenBy(item => item.Id));

    public Task<AgendaItem?> GetAgendaItemAsync(int agendaItemId) => Task.FromResult(_items.GetValueOrDefault(agendaItemId));

    public Task AddAgendaItemAsync(Meeting meeting, AgendaItem item)
    {
        ThrowIfFailing();
        item.AssignId(_nextId++);
        _items[item.Id] = item;

        return Task.CompletedTask;
    }

    public Task UpdateAgendaItemsAsync(Meeting meeting, IReadOnlyList<AgendaItem> items) => Save();

    public Task RemoveAgendaItemAsync(Meeting meeting, int agendaItemId, IReadOnlyList<AgendaItem> remainingItems)
    {
        ThrowIfFailing();
        RemoveItem(agendaItemId);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MeetingAttendee>> GetAttendeesAsync(int meetingId) =>
        List(_attendees.Values.Where(attendee => attendee.MeetingId == meetingId).OrderBy(attendee => attendee.Id));

    public Task<MeetingAttendee?> GetAttendeeAsync(int attendeeId) => Task.FromResult(_attendees.GetValueOrDefault(attendeeId));

    public Task AddAttendeeAsync(Meeting meeting, MeetingAttendee attendee)
    {
        ThrowIfFailing();
        attendee.AssignId(_nextId++);
        _attendees[attendee.Id] = attendee;

        return Task.CompletedTask;
    }

    public Task UpdateAttendeeAsync(Meeting meeting, MeetingAttendee attendee) => Save();

    public Task RemoveAttendeeAsync(Meeting meeting, int attendeeId)
    {
        ThrowIfFailing();
        _attendees.Remove(attendeeId);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MeetingDecision>> GetDecisionsAsync(int meetingId) =>
        List(_decisions.Values.Where(decision => _items.TryGetValue(decision.AgendaItemId, out var item) && item.MeetingId == meetingId).OrderBy(decision => decision.Id));

    public Task<MeetingDecision?> GetDecisionAsync(int decisionId) => Task.FromResult(_decisions.GetValueOrDefault(decisionId));

    public Task AddDecisionAsync(Meeting meeting, MeetingDecision decision)
    {
        ThrowIfFailing();
        decision.AssignId(_nextId++);
        _decisions[decision.Id] = decision;

        return Task.CompletedTask;
    }

    public Task UpdateDecisionAsync(Meeting meeting, MeetingDecision decision) => Save();

    public Task RemoveDecisionAsync(Meeting meeting, int decisionId)
    {
        ThrowIfFailing();
        _decisions.Remove(decisionId);
        _followUps.RemoveAll(followUp => followUp.MeetingDecisionId == decisionId);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DecisionFollowUp>> GetFollowUpsAsync(int meetingId)
    {
        var decisionIds = _decisions.Values
            .Where(decision => _items.TryGetValue(decision.AgendaItemId, out var item) && item.MeetingId == meetingId)
            .Select(decision => decision.Id)
            .ToHashSet();

        return List(_followUps.Where(followUp => decisionIds.Contains(followUp.MeetingDecisionId)));
    }

    public Task AddFollowUpAsync(DecisionFollowUp followUp)
    {
        ThrowIfFailing();
        _followUps.Add(followUp);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AgendaItem>> GetAgendaItemsForBoardCaseAsync(int boardCaseId) =>
        List(_items.Values.Where(item => item.BoardCaseId == boardCaseId));

    public Task<IReadOnlyList<MeetingDecision>> GetDecisionsForBoardCaseAsync(int boardCaseId) =>
        List(_decisions.Values.Where(decision => decision.BoardCaseId == boardCaseId).OrderBy(decision => decision.Id));

    private void RemoveItem(int agendaItemId)
    {
        foreach (var decision in _decisions.Values.Where(decision => decision.AgendaItemId == agendaItemId).ToList())
        {
            _decisions.Remove(decision.Id);
            _followUps.RemoveAll(followUp => followUp.MeetingDecisionId == decision.Id);
        }

        _items.Remove(agendaItemId);
    }

    private Task Save()
    {
        ThrowIfFailing();

        return Task.CompletedTask;
    }

    private Task<IReadOnlyList<T>> List<T>(IEnumerable<T> values)
    {
        ThrowIfFailing();
        IReadOnlyList<T> list = values.ToList();

        return Task.FromResult(list);
    }

    private void ThrowIfFailing()
    {
        if (IsFailing)
        {
            throw new IOException("The database is unavailable.");
        }
    }
}
