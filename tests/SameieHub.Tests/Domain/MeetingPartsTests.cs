using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

/// <summary>The rules of what a meeting contains: agenda items, attendees, decisions and the approved version.</summary>
public class MeetingPartsTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AgendaItem_OnlyTitle_IsNotHandledAndUnlinked()
    {
        var item = new AgendaItem(1, 1, new AgendaItemDetails { Title = "  Godkjenning av innkalling " });

        Assert.Equal("Godkjenning av innkalling", item.Title);
        Assert.Equal(AgendaItemStatus.NotHandled, item.Status);
        Assert.Null(item.BoardCaseId);
        Assert.Equal(1, item.Position);
    }

    [Fact]
    public void AgendaItem_InvalidValues_NameTheProperty()
    {
        Assert.Equal("Title", Assert.ThrowsAny<ArgumentException>(() => new AgendaItem(1, 1, new AgendaItemDetails { Title = " " })).ParamName);
        Assert.Equal("Status", Assert.ThrowsAny<ArgumentException>(() => new AgendaItem(1, 1, new AgendaItemDetails { Title = "a", Status = (AgendaItemStatus)0 })).ParamName);
        Assert.Equal("BoardCaseId", Assert.ThrowsAny<ArgumentException>(() => new AgendaItem(1, 1, new AgendaItemDetails { Title = "a", BoardCaseId = 0 })).ParamName);
        Assert.ThrowsAny<ArgumentException>(() => new AgendaItem(1, 0, new AgendaItemDetails { Title = "a" }));
    }

    [Fact]
    public void Attendee_StoresRoleAttendanceAndVotingRight()
    {
        var attendee = new MeetingAttendee(1, new MeetingAttendeeDetails
        {
            Name = "Test Person",
            Role = "Styreleder",
            Attendance = AttendanceStatus.ByProxy,
            HasVotingRight = true
        });

        Assert.Equal("Styreleder", attendee.Role);
        Assert.Equal(AttendanceStatus.ByProxy, attendee.Attendance);
        Assert.True(attendee.HasVotingRight);
        Assert.Equal("Name", Assert.ThrowsAny<ArgumentException>(() => new MeetingAttendee(1, new MeetingAttendeeDetails { Name = "" })).ParamName);
    }

    [Fact]
    public void Decision_NewProposal_IsNotDecidedAndHasNoVotes()
    {
        var decision = new MeetingDecision(1, new MeetingDecisionDetails { Proposal = "Male gjerdet" });

        Assert.Equal(DecisionResult.NotDecided, decision.Result);
        Assert.Null(decision.VotesFor);
        Assert.Null(decision.BoardCaseId);
    }

    [Theory]
    [InlineData(-1, 0, 0, "VotesFor")]
    [InlineData(0, -1, 0, "VotesAgainst")]
    [InlineData(0, 0, -1, "VotesAbstained")]
    public void Decision_NegativeVotes_AreRefused(int votesFor, int against, int abstained, string field)
    {
        var details = new MeetingDecisionDetails { Proposal = "a", VotesFor = votesFor, VotesAgainst = against, VotesAbstained = abstained };

        var exception = Assert.ThrowsAny<ArgumentException>(() => new MeetingDecision(1, details));

        Assert.Equal(field, exception.ParamName);
    }

    [Fact]
    public void Snapshot_KeepsItsOwnCopy_OfAgendaAttendeesDecisionsAndCaseTitles()
    {
        var meeting = new Meeting(new MeetingDetails { Title = "Styremøte", Date = new DateOnly(2026, 12, 10), StartTime = new TimeOnly(18, 30) }, Start);
        meeting.UpdateMinutes("Samlet referat", Start);
        var second = Identified(new AgendaItem(1, 2, new AgendaItemDetails { Title = "Punkt to" }), item => item.AssignId(20));
        var first = Identified(new AgendaItem(1, 1, new AgendaItemDetails { Title = "Punkt en", Minutes = "Referat en", BoardCaseId = 5 }), item => item.AssignId(10));
        var decision = new MeetingDecision(10, new MeetingDecisionDetails { Proposal = "Vedta", Result = DecisionResult.Adopted, VotesFor = 3, BoardCaseId = 5 });
        var attendee = new MeetingAttendee(1, new MeetingAttendeeDetails { Name = "Test Person" });

        var snapshot = MeetingSnapshot.Create(meeting, [second, first], [attendee], [decision], new Dictionary<int, string> { [5] = "Gjerde" });
        first.Update(first.ToDetails() with { Title = "Endret etterpå" });
        var read = MeetingSnapshot.FromJson(snapshot.ToJson());

        Assert.Equal("Samlet referat", read.Minutes);
        Assert.Equal(new TimeOnly(18, 30), read.StartTime);
        Assert.Equal(["Punkt en", "Punkt to"], read.AgendaItems.Select(item => item.Title).ToList());
        Assert.Equal("Gjerde", read.AgendaItems[0].BoardCaseTitle);
        Assert.Equal(DecisionResult.Adopted, read.AgendaItems[0].Decisions.Single().Result);
        Assert.Equal(3, read.AgendaItems[0].Decisions.Single().VotesFor);
        Assert.Equal("Test Person", read.Attendees.Single().Name);
    }

    [Fact]
    public void MinutesVersion_NeedsAPositiveNumberUtcTimeAndContent()
    {
        Assert.ThrowsAny<ArgumentException>(() => new MeetingMinutesVersion(1, 0, Start, "{}"));
        Assert.ThrowsAny<ArgumentException>(() => new MeetingMinutesVersion(1, 1, new DateTime(2026, 12, 1), "{}"));
        Assert.ThrowsAny<ArgumentException>(() => new MeetingMinutesVersion(1, 1, Start, " "));
    }

    private static T Identified<T>(T entity, Action<T> assign)
    {
        assign(entity);

        return entity;
    }
}
