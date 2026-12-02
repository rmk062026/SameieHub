using Microsoft.EntityFrameworkCore;
using SameieHub.Domain;

namespace SameieHub.Infrastructure.Persistence;

/// <summary>
/// Each method uses its own short-lived DbContext. A change to a part of a meeting is saved together with the meeting in one
/// call to SaveChanges, which SQLite carries out as one transaction.
/// </summary>
public class EfMeetingRepository : IMeetingRepository
{
    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfMeetingRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task AddAsync(Meeting meeting)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Add(meeting);
        await context.SaveChangesAsync();
    }

    public async Task<Meeting?> GetByIdAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.Meetings.AsNoTracking().FirstOrDefaultAsync(meeting => meeting.Id == id);
    }

    public async Task<IReadOnlyList<Meeting>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.Meetings.AsNoTracking().OrderBy(meeting => meeting.Id).ToListAsync();
    }

    public async Task UpdateAsync(Meeting meeting)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        await context.SaveChangesAsync();
    }

    public async Task ApproveAsync(Meeting meeting, MeetingMinutesVersion version)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.MeetingMinutesVersions.Add(version);
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(int meetingId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        var items = await context.AgendaItems.Where(item => item.MeetingId == meetingId).ToListAsync();
        var itemIds = items.Select(item => item.Id).ToList();
        context.MeetingDecisions.RemoveRange(await context.MeetingDecisions.Where(decision => itemIds.Contains(decision.AgendaItemId)).ToListAsync());
        context.AgendaItems.RemoveRange(items);
        context.MeetingAttendees.RemoveRange(await context.MeetingAttendees.Where(attendee => attendee.MeetingId == meetingId).ToListAsync());

        var meeting = await context.Meetings.FirstOrDefaultAsync(existing => existing.Id == meetingId);
        if (meeting != null)
        {
            context.Meetings.Remove(meeting);
        }

        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<MeetingMinutesVersion>> GetMinutesVersionsAsync(int meetingId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeetingMinutesVersions.AsNoTracking()
            .Where(version => version.MeetingId == meetingId)
            .OrderBy(version => version.VersionNumber)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<AgendaItem>> GetAgendaItemsAsync(int meetingId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.AgendaItems.AsNoTracking()
            .Where(item => item.MeetingId == meetingId)
            .OrderBy(item => item.Position)
            .ThenBy(item => item.Id)
            .ToListAsync();
    }

    public async Task<AgendaItem?> GetAgendaItemAsync(int agendaItemId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.AgendaItems.AsNoTracking().FirstOrDefaultAsync(item => item.Id == agendaItemId);
    }

    public async Task AddAgendaItemAsync(Meeting meeting, AgendaItem item)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.AgendaItems.Add(item);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAgendaItemsAsync(Meeting meeting, IReadOnlyList<AgendaItem> items)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.AgendaItems.UpdateRange(items);
        await context.SaveChangesAsync();
    }

    public async Task RemoveAgendaItemAsync(Meeting meeting, int agendaItemId, IReadOnlyList<AgendaItem> remainingItems)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.MeetingDecisions.RemoveRange(await context.MeetingDecisions.Where(decision => decision.AgendaItemId == agendaItemId).ToListAsync());
        var item = await context.AgendaItems.FirstOrDefaultAsync(existing => existing.Id == agendaItemId);
        if (item != null)
        {
            context.AgendaItems.Remove(item);
        }

        context.AgendaItems.UpdateRange(remainingItems);
        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<MeetingAttendee>> GetAttendeesAsync(int meetingId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeetingAttendees.AsNoTracking()
            .Where(attendee => attendee.MeetingId == meetingId)
            .OrderBy(attendee => attendee.Id)
            .ToListAsync();
    }

    public async Task<MeetingAttendee?> GetAttendeeAsync(int attendeeId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeetingAttendees.AsNoTracking().FirstOrDefaultAsync(attendee => attendee.Id == attendeeId);
    }

    public async Task AddAttendeeAsync(Meeting meeting, MeetingAttendee attendee)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.MeetingAttendees.Add(attendee);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAttendeeAsync(Meeting meeting, MeetingAttendee attendee)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.MeetingAttendees.Update(attendee);
        await context.SaveChangesAsync();
    }

    public async Task RemoveAttendeeAsync(Meeting meeting, int attendeeId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        var attendee = await context.MeetingAttendees.FirstOrDefaultAsync(existing => existing.Id == attendeeId);
        if (attendee != null)
        {
            context.MeetingAttendees.Remove(attendee);
        }

        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<MeetingDecision>> GetDecisionsAsync(int meetingId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeetingDecisions.AsNoTracking()
            .Where(decision => context.AgendaItems.Any(item => item.Id == decision.AgendaItemId && item.MeetingId == meetingId))
            .OrderBy(decision => decision.Id)
            .ToListAsync();
    }

    public async Task<MeetingDecision?> GetDecisionAsync(int decisionId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeetingDecisions.AsNoTracking().FirstOrDefaultAsync(decision => decision.Id == decisionId);
    }

    public async Task AddDecisionAsync(Meeting meeting, MeetingDecision decision)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.MeetingDecisions.Add(decision);
        await context.SaveChangesAsync();
    }

    public async Task UpdateDecisionAsync(Meeting meeting, MeetingDecision decision)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        context.MeetingDecisions.Update(decision);
        await context.SaveChangesAsync();
    }

    public async Task RemoveDecisionAsync(Meeting meeting, int decisionId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meetings.Update(meeting);
        var decision = await context.MeetingDecisions.FirstOrDefaultAsync(existing => existing.Id == decisionId);
        if (decision != null)
        {
            context.MeetingDecisions.Remove(decision);
        }

        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<DecisionFollowUp>> GetFollowUpsAsync(int meetingId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.DecisionFollowUps.AsNoTracking()
            .Where(followUp => context.MeetingDecisions.Any(decision =>
                decision.Id == followUp.MeetingDecisionId
                && context.AgendaItems.Any(item => item.Id == decision.AgendaItemId && item.MeetingId == meetingId)))
            .OrderBy(followUp => followUp.TaskItemId)
            .ToListAsync();
    }

    public async Task AddFollowUpAsync(DecisionFollowUp followUp)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.DecisionFollowUps.Add(followUp);
        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<AgendaItem>> GetAgendaItemsForBoardCaseAsync(int boardCaseId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.AgendaItems.AsNoTracking().Where(item => item.BoardCaseId == boardCaseId).OrderBy(item => item.Id).ToListAsync();
    }

    public async Task<IReadOnlyList<MeetingDecision>> GetDecisionsForBoardCaseAsync(int boardCaseId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeetingDecisions.AsNoTracking().Where(decision => decision.BoardCaseId == boardCaseId).OrderBy(decision => decision.Id).ToListAsync();
    }
}
