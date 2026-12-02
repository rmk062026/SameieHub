using SameieHub.Domain;
using SameieHub.Tests.Fakes;

namespace SameieHub.Tests.Domain;

public class MeetingServiceTests
{
    private static readonly DateTime StartTime = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly FakeMeetingRepository _meetings = new();
    private readonly FakeBoardCaseRepository _boardCases = new();
    private readonly FakeTaskItemRepository _taskRepository = new();
    private readonly ManualTimeProvider _time = new(StartTime);
    private readonly MeetingService _service;
    private readonly BoardCaseService _boardCaseService;

    public MeetingServiceTests()
    {
        var units = new FakeHousingUnitRepository();
        var tasks = new TaskItemService(_taskRepository, units, _boardCases, _time);
        _boardCaseService = new BoardCaseService(_boardCases, units, _time);
        _service = new MeetingService(_meetings, _boardCases, tasks, _time);
    }

    private static MeetingDetails Details(string title = "Styremøte") => new() { Title = title, Date = new DateOnly(2026, 12, 10) };

    private async Task<Meeting> RegisterAsync() => await _service.RegisterAsync(Details());

    private async Task<(Meeting Meeting, AgendaItem Item, MeetingDecision Decision)> MeetingWithDecisionAsync(DecisionResult result = DecisionResult.Adopted)
    {
        var meeting = await RegisterAsync();
        var item = await _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde" });
        var decision = await _service.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Male gjerdet", Result = result });

        return (meeting, item, decision);
    }

    private async Task ApproveAsync(int meetingId)
    {
        await _service.ChangeStatusAsync(meetingId, MeetingStatus.Held);
        await _service.ChangeStatusAsync(meetingId, MeetingStatus.Approved);
    }

    [Fact]
    public async Task Register_StoresAPlannedMeetingWithTheTimeOfTheClock()
    {
        var meeting = await RegisterAsync();

        Assert.True(meeting.Id > 0);
        Assert.Equal(MeetingStatus.Planned, meeting.Status);
        Assert.Equal(StartTime, meeting.CreatedAt);
        Assert.Single(await _service.GetAllAsync());
    }

    [Fact]
    public async Task Register_Invalid_StoresNothing()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _service.RegisterAsync(Details(" ")));

        Assert.Empty(await _service.GetAllAsync());
    }

    [Fact]
    public async Task Operations_OnAnUnknownId_ThrowNotFound()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.UpdateDetailsAsync(99, Details()));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.AddAgendaItemAsync(99, new AgendaItemDetails { Title = "a" }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.UpdateAttendeeAsync(99, new MeetingAttendeeDetails { Name = "a" }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.RemoveDecisionAsync(99));
        Assert.Null(await _service.GetContentAsync(99));
    }

    [Fact]
    public async Task AgendaItems_AreNumbered_MovedAndRenumberedAfterRemoval()
    {
        var meeting = await RegisterAsync();
        var first = await _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "A" });
        var second = await _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "B" });
        var third = await _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "C" });

        await _service.MoveAgendaItemAsync(third.Id, up: true);
        await _service.MoveAgendaItemAsync(first.Id, up: true);
        Assert.Equal(["A", "C", "B"], await TitlesAsync(meeting.Id));

        await _service.RemoveAgendaItemAsync(first.Id);

        Assert.Equal(["C", "B"], await TitlesAsync(meeting.Id));
        Assert.Equal([1, 2], (await _service.GetContentAsync(meeting.Id))!.AgendaItems.Select(item => item.Position).ToList());
        Assert.Equal(2, second.Position);
    }

    [Fact]
    public async Task ALinkToABoardCaseThatDoesNotExist_IsRefused()
    {
        var (meeting, item, decision) = await MeetingWithDecisionAsync();

        var agenda = await Assert.ThrowsAnyAsync<ArgumentException>(() => _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "a", BoardCaseId = 42 }));
        var change = await Assert.ThrowsAnyAsync<ArgumentException>(() => _service.UpdateAgendaItemAsync(item.Id, new AgendaItemDetails { Title = "a", BoardCaseId = 42 }));
        var decided = await Assert.ThrowsAnyAsync<ArgumentException>(() => _service.UpdateDecisionAsync(decision.Id, decision.ToDetails() with { BoardCaseId = 42 }));

        Assert.All([agenda, change, decided], exception => Assert.Equal("BoardCaseId", exception.ParamName));
    }

    [Fact]
    public async Task Approve_StoresAMinutesVersionWithTheContentOfThatMoment()
    {
        var boardCase = await _boardCaseService.RegisterAsync(new BoardCaseDetails { Title = "Vedlikehold av gjerde" });
        var meeting = await RegisterAsync();
        var item = await _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde", BoardCaseId = boardCase.Id, Status = AgendaItemStatus.Handled });
        await _service.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Male", Result = DecisionResult.Adopted, VotesFor = 2, BoardCaseId = boardCase.Id });
        await _service.AddAttendeeAsync(meeting.Id, new MeetingAttendeeDetails { Name = "Test Person", Attendance = AttendanceStatus.Present });
        await _service.UpdateMinutesAsync(meeting.Id, "Samlet referat");

        await ApproveAsync(meeting.Id);

        var content = (await _service.GetContentAsync(meeting.Id))!;
        Assert.Equal(MeetingStatus.Approved, content.Meeting.Status);
        var version = Assert.Single(content.MinutesVersions);
        Assert.Equal(1, version.VersionNumber);
        var snapshot = version.ReadSnapshot();
        Assert.Equal("Samlet referat", snapshot.Minutes);
        Assert.Equal("Vedlikehold av gjerde", snapshot.AgendaItems.Single().BoardCaseTitle);
        Assert.Equal(2, snapshot.AgendaItems.Single().Decisions.Single().VotesFor);
        Assert.Equal("Test Person", snapshot.Attendees.Single().Name);
        Assert.Null((await _boardCaseService.GetByIdAsync(boardCase.Id))!.Decision);
    }

    [Fact]
    public async Task AnApprovedMeeting_RefusesEveryChangeToItsContent()
    {
        var (meeting, item, decision) = await MeetingWithDecisionAsync();
        var attendee = await _service.AddAttendeeAsync(meeting.Id, new MeetingAttendeeDetails { Name = "Test Person" });
        await ApproveAsync(meeting.Id);

        Func<Task>[] changes =
        [
            () => _service.UpdateDetailsAsync(meeting.Id, Details("Endret")),
            () => _service.UpdateMinutesAsync(meeting.Id, "Endret"),
            () => _service.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Nytt" }),
            () => _service.UpdateAgendaItemAsync(item.Id, new AgendaItemDetails { Title = "Endret" }),
            () => _service.MoveAgendaItemAsync(item.Id, up: true),
            () => _service.RemoveAgendaItemAsync(item.Id),
            () => _service.AddAttendeeAsync(meeting.Id, new MeetingAttendeeDetails { Name = "Ny" }),
            () => _service.UpdateAttendeeAsync(attendee.Id, new MeetingAttendeeDetails { Name = "Endret" }),
            () => _service.RemoveAttendeeAsync(attendee.Id),
            () => _service.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Nytt" }),
            () => _service.UpdateDecisionAsync(decision.Id, new MeetingDecisionDetails { Proposal = "Endret" }),
            () => _service.RemoveDecisionAsync(decision.Id),
            () => _service.DeleteAsync(meeting.Id)
        ];

        foreach (var change in changes)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(change);
        }

        var content = (await _service.GetContentAsync(meeting.Id))!;
        Assert.Equal("Gjerde", content.AgendaItems.Single().Title);
        Assert.Equal("Male gjerdet", content.Decisions.Single().Proposal);
        Assert.Equal("Test Person", content.Attendees.Single().Name);
    }

    [Fact]
    public async Task Reopen_AllowsChanges_AndTheNextApprovalAddsAVersionWithoutTouchingTheFirst()
    {
        var (meeting, item, _) = await MeetingWithDecisionAsync();
        await ApproveAsync(meeting.Id);

        await _service.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        await _service.UpdateAgendaItemAsync(item.Id, new AgendaItemDetails { Title = "Gjerde og port" });
        await _service.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved);

        var versions = (await _service.GetContentAsync(meeting.Id))!.MinutesVersions;
        Assert.Equal([1, 2], versions.Select(version => version.VersionNumber).ToList());
        Assert.Equal("Gjerde", versions[0].ReadSnapshot().AgendaItems.Single().Title);
        Assert.Equal("Gjerde og port", versions[1].ReadSnapshot().AgendaItems.Single().Title);
    }

    [Fact]
    public async Task ChangeStatus_ToTheSameStatus_AddsNoVersion()
    {
        var meeting = await RegisterAsync();
        await ApproveAsync(meeting.Id);

        await _service.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved);

        Assert.Single((await _service.GetContentAsync(meeting.Id))!.MinutesVersions);
    }

    [Fact]
    public async Task ChangeStatus_NotAllowedByTheRules_ChangesNothing()
    {
        var meeting = await RegisterAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved));

        var content = (await _service.GetContentAsync(meeting.Id))!;
        Assert.Equal(MeetingStatus.Planned, content.Meeting.Status);
        Assert.Empty(content.MinutesVersions);
    }

    [Theory]
    [InlineData(MeetingStatus.Planned)]
    [InlineData(MeetingStatus.Cancelled)]
    public async Task Delete_PlannedOrCancelled_RemovesTheMeetingAndItsContent(MeetingStatus status)
    {
        var (meeting, item, decision) = await MeetingWithDecisionAsync();
        await _service.ChangeStatusAsync(meeting.Id, status);

        await _service.DeleteAsync(meeting.Id);

        Assert.Empty(await _service.GetAllAsync());
        Assert.Null(await _meetings.GetAgendaItemAsync(item.Id));
        Assert.Null(await _meetings.GetDecisionAsync(decision.Id));
    }

    [Fact]
    public async Task Delete_AMeetingThatWasHeldOrOnceApproved_IsRefused()
    {
        var held = await RegisterAsync();
        await _service.ChangeStatusAsync(held.Id, MeetingStatus.Held);
        var reopened = await RegisterAsync();
        await ApproveAsync(reopened.Id);
        await _service.ChangeStatusAsync(reopened.Id, MeetingStatus.Held);
        await _service.ChangeStatusAsync(reopened.Id, MeetingStatus.Planned);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.DeleteAsync(held.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.DeleteAsync(reopened.Id));

        Assert.Equal(2, (await _service.GetAllAsync()).Count);
    }

    [Fact]
    public async Task FollowUp_ForAnAdoptedDecision_CreatesATaskLinkedToTheDecision_AlsoAfterApproval()
    {
        var (meeting, _, decision) = await MeetingWithDecisionAsync();
        await ApproveAsync(meeting.Id);

        var task = await _service.CreateFollowUpAsync(decision.Id, new TaskItemDetails { Title = "Kjøp maling" });

        var content = (await _service.GetContentAsync(meeting.Id))!;
        Assert.Equal(task.Id, content.FollowUps.Single().TaskItemId);
        Assert.Equal(decision.Id, content.FollowUps.Single().MeetingDecisionId);
        Assert.Single(content.MinutesVersions);
    }

    [Theory]
    [InlineData(DecisionResult.Rejected, MeetingStatus.Held)]
    [InlineData(DecisionResult.Adopted, MeetingStatus.Planned)]
    public async Task FollowUp_WithoutAnAdoptedDecisionInAHeldMeeting_CreatesNoTask(DecisionResult result, MeetingStatus status)
    {
        var (meeting, _, decision) = await MeetingWithDecisionAsync(result);
        await _service.ChangeStatusAsync(meeting.Id, status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateFollowUpAsync(decision.Id, new TaskItemDetails { Title = "a" }));

        Assert.Empty(await _taskRepository.GetAllAsync());
    }

    [Fact]
    public async Task ForBoardCase_ListsMeetingsFromBothAgendaAndDecisions()
    {
        var boardCase = await _boardCaseService.RegisterAsync(new BoardCaseDetails { Title = "Gjerde" });
        var agendaOnly = await RegisterAsync();
        await _service.AddAgendaItemAsync(agendaOnly.Id, new AgendaItemDetails { Title = "a", BoardCaseId = boardCase.Id });
        var (decisionOnly, _, decision) = await MeetingWithDecisionAsync();
        await _service.UpdateDecisionAsync(decision.Id, decision.ToDetails() with { BoardCaseId = boardCase.Id });

        var meetings = await _service.GetForBoardCaseAsync(boardCase.Id);

        Assert.Equal(2, meetings.Count);
        Assert.Single(meetings.Single(entry => entry.Meeting.Id == decisionOnly.Id).Decisions);
        Assert.Empty(meetings.Single(entry => entry.Meeting.Id == agendaOnly.Id).Decisions);
    }

    private async Task<List<string>> TitlesAsync(int meetingId)
    {
        return (await _service.GetContentAsync(meetingId))!.AgendaItems.Select(item => item.Title).ToList();
    }
}
