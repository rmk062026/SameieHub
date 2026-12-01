using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using SameieHub.Domain;
using SameieHub.Web.Components.Pages.BoardCases;
using SameieHub.Web.Components.Pages.Meetings;

namespace SameieHub.Tests.Web;

/// <summary>The meeting pages: registering, editing the content, the status actions and what a locked meeting shows.</summary>
public class MeetingPagesTests : UiTestBase
{
    private Task<Meeting> RegisterMeetingAsync(string title = "Styremøte desember", MeetingType type = MeetingType.BoardMeeting)
    {
        return Meetings.RegisterAsync(new MeetingDetails { Title = title, Type = type, Date = new DateOnly(2026, 12, 10), StartTime = new TimeOnly(18, 0) });
    }

    private IRenderedComponent<MeetingDetail> RenderDetail(int id)
    {
        return Render<MeetingDetail>(parameters => parameters.Add(page => page.Id, id));
    }

    private async Task<MeetingContent> ContentAsync(int id) => (await Meetings.GetContentAsync(id))!;

    [Fact]
    public void List_WithoutMeetings_ShowsHowToStart()
    {
        var cut = Render<MeetingList>();

        Assert.Contains("Ingen møter registrert ennå", cut.FindByTestId("no-meetings").TextContent);
        Assert.NotNull(cut.Find("a[href='/moter/ny']"));
    }

    [Fact]
    public async Task List_ShowsPlannedMeetingsWithTypeStatusAndLink()
    {
        var meeting = await RegisterMeetingAsync("Årsmøte 2027", MeetingType.OwnersMeeting);

        var cut = Render<MeetingList>();

        var row = cut.Find("tbody tr").TextContent;
        Assert.Contains("Årsmøte 2027", row);
        Assert.Contains("Årsmøte / sameiermøte", row);
        Assert.Contains("10.12.2026 kl. 18:00", row);
        Assert.Contains("Planlagt", row);
        Assert.NotNull(cut.Find($"a[href='/moter/{meeting.Id}']"));
    }

    [Fact]
    public async Task Create_RegistersTheMeeting_AndGoesToItsPage()
    {
        var cut = Render<MeetingCreate>();

        cut.Find("#title").Change("Styremøte januar");
        cut.Find("#date").Change("2027-01-14");
        cut.Find("form").Submit();

        var meeting = Assert.Single(await Meetings.GetAllAsync());
        Assert.Equal(new DateOnly(2027, 1, 14), meeting.Date);
        Assert.EndsWith($"/moter/{meeting.Id}?status=opprettet", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Create_WithoutTitleAndDate_ShowsMessages_AndSavesNothing()
    {
        var cut = Render<MeetingCreate>();

        cut.Find("form").Submit();

        Assert.Contains("Tittelen må fylles ut.", cut.Markup);
        Assert.Contains("Velg en dato.", cut.Markup);
        Assert.Empty(await Meetings.GetAllAsync());
    }

    [Fact]
    public async Task Detail_AddsAnAgendaItemADecisionAndAnAttendee()
    {
        var meeting = await RegisterMeetingAsync();
        var cut = RenderDetail(meeting.Id);

        cut.Find("#add-agenda-item").Click();
        cut.Find(".item-title").Change("Male gjerdet");
        cut.Find(".save-item").Click();
        cut.FindByTestId("add-decision").Click();
        cut.Find(".proposal").Change("Gjerdet males til våren.");
        cut.Find(".result").Change(nameof(DecisionResult.Adopted));
        cut.Find(".votes-for").Change("3");
        cut.Find(".save-decision").Click();
        cut.Find("#attendee-name").Change("Test Person");
        cut.Find("#attendee-vote").Change(true);
        cut.Find("#save-attendee").Click();

        var content = await ContentAsync(meeting.Id);
        Assert.Equal("Male gjerdet", content.AgendaItems.Single().Title);
        Assert.Equal(DecisionResult.Adopted, content.Decisions.Single().Result);
        Assert.Equal(3, content.Decisions.Single().VotesFor);
        Assert.True(content.Attendees.Single().HasVotingRight);
        Assert.Contains("Gjerdet males til våren.", cut.FindByTestId("decision").TextContent);
        Assert.Contains("For 3", cut.FindByTestId("decision").TextContent);
        Assert.Contains("Test Person", cut.FindByTestId("attendee").TextContent);
    }

    [Fact]
    public async Task Detail_AgendaItemWithoutTitle_ShowsAMessage_AndKeepsTheEditorOpen()
    {
        var meeting = await RegisterMeetingAsync();
        var cut = RenderDetail(meeting.Id);

        cut.Find("#add-agenda-item").Click();
        cut.Find(".save-item").Click();

        Assert.Contains("Tittelen må fylles ut", cut.Markup);
        Assert.NotNull(cut.FindByTestId("agenda-editor"));
        Assert.Empty((await ContentAsync(meeting.Id)).AgendaItems);
    }

    [Fact]
    public async Task Detail_ApprovingLocksTheMeeting_AndShowsTheStoredVersion()
    {
        var meeting = await RegisterMeetingAsync();
        await Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde" });
        var cut = RenderDetail(meeting.Id);

        cut.FindByTestId("main-action").Click();
        cut.Find("#summary-minutes").Change("Møtet ble gjennomført.");
        cut.Find("#save-minutes").Click();
        cut.FindByTestId("main-action").Click();

        Assert.Equal(MeetingStatus.Approved, (await ContentAsync(meeting.Id)).Meeting.Status);
        Assert.Contains("godkjent og låst", cut.FindByTestId("meeting-locked").TextContent);
        Assert.Contains("Versjon 1", cut.FindByTestId("minutes-version").TextContent);
        Assert.Contains("Møtet ble gjennomført.", cut.FindByTestId("minutes-version").TextContent);
        Assert.Empty(cut.FindAll("#add-agenda-item"));
        Assert.DoesNotContain("Flere handlinger", cut.Markup);
        Assert.Empty(cut.FindAll("#summary-minutes"));
        Assert.Empty(cut.FindAll("[data-testid='attendee-editor']"));
        Assert.Empty(cut.FindAll("[data-testid='delete-meeting']"));
        Assert.Empty(cut.FindAll($"a[href='/moter/{meeting.Id}/rediger']"));
    }

    [Fact]
    public async Task Detail_ReopeningNeedsConfirmation_AndKeepsTheVersion()
    {
        var meeting = await RegisterMeetingAsync();
        await Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        await Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved);
        var cut = RenderDetail(meeting.Id);

        cut.FindByTestId("main-action").Click();
        Assert.Equal(MeetingStatus.Approved, (await ContentAsync(meeting.Id)).Meeting.Status);
        cut.Find("#confirm-reopen").Click();

        var content = await ContentAsync(meeting.Id);
        Assert.Equal(MeetingStatus.Held, content.Meeting.Status);
        Assert.Single(content.MinutesVersions);
        Assert.NotNull(cut.Find("#add-agenda-item"));
    }

    [Fact]
    public async Task Detail_CancelledMeeting_IsLocked_AndCanBePlannedAgain()
    {
        var meeting = await RegisterMeetingAsync();
        var cut = RenderDetail(meeting.Id);

        cut.FindByTestId("cancel-meeting").Click();

        Assert.Contains("avlyst og låst", cut.FindByTestId("meeting-locked").TextContent);
        cut.FindByTestId("main-action").Click();
        Assert.Equal(MeetingStatus.Planned, (await ContentAsync(meeting.Id)).Meeting.Status);
    }

    [Fact]
    public async Task Detail_AdoptedDecisionOnAHeldMeeting_CanBecomeAFollowUpTask()
    {
        var meeting = await RegisterMeetingAsync();
        var item = await Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde" });
        await Meetings.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Male", Result = DecisionResult.Adopted });
        await Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        var cut = RenderDetail(meeting.Id);

        cut.FindByTestId("add-follow-up").Click();
        cut.Find(".follow-title").Change("Kjøp maling");
        cut.Find(".save-follow-up").Click();

        var task = Assert.Single(await Services.GetRequiredService<TaskItemService>().GetAllAsync());
        Assert.Equal("Kjøp maling", task.Title);
        Assert.Contains("Kjøp maling", cut.FindByTestId("follow-up").TextContent);
    }

    [Fact]
    public async Task Detail_PlannedMeeting_OffersNoFollowUpTask()
    {
        var meeting = await RegisterMeetingAsync();
        var item = await Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde" });
        await Meetings.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Male", Result = DecisionResult.Adopted });

        var cut = RenderDetail(meeting.Id);

        Assert.Empty(cut.FindAll("[data-testid='add-follow-up']"));
    }

    [Fact]
    public async Task Detail_DeletesAPlannedMeeting_OnlyAfterConfirmation()
    {
        var meeting = await RegisterMeetingAsync();
        var cut = RenderDetail(meeting.Id);

        cut.FindByTestId("delete-meeting").QuerySelector("button")!.Click();
        Assert.Single(await Meetings.GetAllAsync());
        cut.Find("#confirm-delete").Click();

        Assert.Empty(await Meetings.GetAllAsync());
        Assert.EndsWith("/moter?status=slettet", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Edit_OfAnApprovedMeeting_ShowsThatItIsLocked_InsteadOfTheForm()
    {
        var meeting = await RegisterMeetingAsync();
        await Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        await Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved);

        var cut = Render<MeetingEdit>(parameters => parameters.Add(page => page.Id, meeting.Id));

        Assert.Contains("er låst", cut.FindByTestId("meeting-locked").TextContent);
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task Detail_RemovingADecisionOrAnAttendee_NeedsConfirmation()
    {
        var meeting = await RegisterMeetingAsync();
        var item = await Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde" });
        await Meetings.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Male" });
        await Meetings.AddAttendeeAsync(meeting.Id, new MeetingAttendeeDetails { Name = "Test Person" });
        var cut = RenderDetail(meeting.Id);

        cut.FindByTestId("remove-decision").Click();
        cut.FindByTestId("remove-attendee").Click();

        Assert.Single((await ContentAsync(meeting.Id)).Decisions);
        Assert.Single((await ContentAsync(meeting.Id)).Attendees);

        cut.FindByTestId("confirm-remove-decision").Click();
        cut.FindByTestId("confirm-remove-attendee").Click();

        Assert.Empty((await ContentAsync(meeting.Id)).Decisions);
        Assert.Empty((await ContentAsync(meeting.Id)).Attendees);
    }

    [Fact]
    public async Task BoardCasePage_ShowsTheMeetingsAndDecisionsForTheCase()
    {
        var boardCase = await Services.GetRequiredService<BoardCaseService>().RegisterAsync(new BoardCaseDetails { Title = "Gjerdet" });
        var meeting = await RegisterMeetingAsync();
        var item = await Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde", BoardCaseId = boardCase.Id });
        await Meetings.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Gjerdet males.", Result = DecisionResult.Adopted, BoardCaseId = boardCase.Id });

        var cut = Render<BoardCaseDetail>(parameters => parameters.Add(page => page.Id, boardCase.Id));

        var section = cut.FindByTestId("case-meetings");
        Assert.Contains("Styremøte desember", section.TextContent);
        Assert.Contains("Vedtatt: Gjerdet males.", section.TextContent);
        Assert.NotNull(section.QuerySelector($"a[href='/moter/{meeting.Id}']"));
    }

    [Fact]
    public void Detail_UnknownMeeting_SaysSo()
    {
        var cut = RenderDetail(999);

        Assert.Contains("Fant ikke møtet", cut.Markup);
    }

    [Fact]
    public void List_WhenTheDatabaseFails_ShowsAnErrorWithoutTechnicalDetails()
    {
        MeetingRepository.IsFailing = true;

        var cut = Render<MeetingList>();

        Assert.Contains("Kunne ikke hente møtene", cut.Find("[role='alert']").TextContent);
        Assert.DoesNotContain("Exception", cut.Markup);
    }
}
