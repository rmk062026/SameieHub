using SameieHub.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Meetings in a real SQLite database: what is stored, what the foreign keys protect and that old data survives the migration.</summary>
public class MeetingPersistenceTests
{
    private static MeetingDetails Details() => new()
    {
        Title = "Årsmøte",
        Type = MeetingType.OwnersMeeting,
        Date = new DateOnly(2026, 12, 10),
        StartTime = new TimeOnly(18, 30),
        Location = "Fellesrommet"
    };

    private static async Task<(Meeting Meeting, AgendaItem Item, MeetingDecision Decision)> FillAsync(SqliteTestDatabase database, int? boardCaseId = null)
    {
        var meeting = await database.Meetings.RegisterAsync(Details());
        var item = await database.Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Gjerde", BoardCaseId = boardCaseId });
        var decision = await database.Meetings.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Male", Result = DecisionResult.Adopted, VotesFor = 3, VotesAgainst = 1 });
        await database.Meetings.AddAttendeeAsync(meeting.Id, new MeetingAttendeeDetails { Name = "Test Person", Role = "Eier", Attendance = AttendanceStatus.Present, HasVotingRight = true });

        return (meeting, item, decision);
    }

    [Fact]
    public async Task EverythingAboutAMeeting_IsReadBackAfterARestart()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (meeting, _, decision) = await FillAsync(database);
        await database.Meetings.UpdateMinutesAsync(meeting.Id, "Samlet referat");
        await database.Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        await database.Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved);
        var task = await database.Meetings.CreateFollowUpAsync(decision.Id, new TaskItemDetails { Title = "Kjøp maling" });

        await database.RestartAsync();

        var content = (await database.Meetings.GetContentAsync(meeting.Id))!;
        Assert.Equal(MeetingType.OwnersMeeting, content.Meeting.Type);
        Assert.Equal(MeetingStatus.Approved, content.Meeting.Status);
        Assert.Equal(new TimeOnly(18, 30), content.Meeting.StartTime);
        Assert.Equal(DateTimeKind.Utc, content.Meeting.CreatedAt.Kind);
        Assert.Equal("Gjerde", content.AgendaItems.Single().Title);
        Assert.Equal(3, content.Decisions.Single().VotesFor);
        Assert.True(content.Attendees.Single().HasVotingRight);
        Assert.Equal("Samlet referat", content.MinutesVersions.Single().ReadSnapshot().Minutes);
        Assert.Equal(DateTimeKind.Utc, content.MinutesVersions.Single().ApprovedAt.Kind);
        Assert.Equal(task.Id, content.FollowUps.Single().TaskItemId);
        Assert.Equal("Approved", await database.QueryTextAsync("SELECT Status FROM Meetings"));
    }

    [Fact]
    public async Task AgendaOrderAndRemoval_AreStored()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var meeting = await database.Meetings.RegisterAsync(Details());
        var first = await database.Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "A" });
        await database.Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "B" });
        var third = await database.Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "C" });
        await database.Meetings.AddDecisionAsync(first.Id, new MeetingDecisionDetails { Proposal = "x" });

        await database.Meetings.MoveAgendaItemAsync(third.Id, up: true);
        await database.Meetings.RemoveAgendaItemAsync(first.Id);
        await database.RestartAsync();

        var content = (await database.Meetings.GetContentAsync(meeting.Id))!;
        Assert.Equal(["C", "B"], content.AgendaItems.Select(item => item.Title).ToList());
        Assert.Equal([1, 2], content.AgendaItems.Select(item => item.Position).ToList());
        Assert.Empty(content.Decisions);
    }

    [Fact]
    public async Task DeletingAPlannedMeeting_RemovesItsContentAndNothingElse()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (meeting, _, _) = await FillAsync(database);
        var (other, _, _) = await FillAsync(database);

        await database.Meetings.DeleteAsync(meeting.Id);

        Assert.Equal(other.Id.ToString(), await database.QueryTextAsync("SELECT group_concat(Id) FROM Meetings"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM AgendaItems"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM MeetingDecisions"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM MeetingAttendees"));
    }

    [Fact]
    public async Task ABoardCaseUsedInAMeeting_CannotBeDeleted()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var onAgenda = await database.BoardCases.RegisterAsync(new BoardCaseDetails { Title = "På agendaen" });
        var inDecision = await database.BoardCases.RegisterAsync(new BoardCaseDetails { Title = "I et vedtak" });
        var (_, _, decision) = await FillAsync(database, onAgenda.Id);
        await database.Meetings.UpdateDecisionAsync(decision.Id, decision.ToDetails() with { BoardCaseId = inDecision.Id });

        await Assert.ThrowsAsync<BoardCaseInUseException>(() => database.BoardCases.DeleteAsync(onAgenda.Id));
        await Assert.ThrowsAsync<BoardCaseInUseException>(() => database.BoardCases.DeleteAsync(inDecision.Id));

        Assert.Equal(2, (await database.BoardCases.GetAllAsync()).Count);
    }

    [Fact]
    public async Task DeletingAFollowUpTask_RemovesOnlyTheLink_NotTheDecision()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var (meeting, _, decision) = await FillAsync(database);
        await database.Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        var task = await database.Meetings.CreateFollowUpAsync(decision.Id, new TaskItemDetails { Title = "Oppfølging" });

        await database.Tasks.DeleteAsync(task.Id);

        var content = (await database.Meetings.GetContentAsync(meeting.Id))!;
        Assert.Empty(content.FollowUps);
        Assert.Single(content.Decisions);
    }

    [Fact]
    public async Task Migrating_AnExistingDatabase_AddsEmptyMeetingTables_AndKeepsMeetingDatesAndDecisionsOnCases()
    {
        await using var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        await database.MigrateToMigrationAsync("AddChargingFacility");
        await database.ExecuteSqlAsync("INSERT INTO HousingUnits (Address, IsActive) VALUES ('Testveien 1', 1)");
        await database.ExecuteSqlAsync(
            "INSERT INTO BoardCases (Title, Status, Priority, CreatedAt, UpdatedAt, MeetingDate, Decision, DecisionDate) VALUES " +
            "('Gammel sak', 'Decided', 'Normal', '2026-11-01 10:00:00', '2026-11-02 10:00:00', '2026-11-05', 'Gammelt vedtak.', '2026-11-05')");
        await database.ExecuteSqlAsync(
            "INSERT INTO TaskItems (Title, Category, Status, Priority, CreatedAt, UpdatedAt, BoardCaseId) VALUES " +
            "('Gammel oppgave', 'General', 'NotStarted', 'Normal', '2026-11-01 10:00:00', '2026-11-01 10:00:00', 1)");
        const string snapshot = "SELECT Title || '|' || Status || '|' || MeetingDate || '|' || Decision || '|' || DecisionDate FROM BoardCases";
        var before = await database.QueryTextAsync(snapshot);

        await database.MigrateToLatestAsync();

        Assert.Equal(before, await database.QueryTextAsync(snapshot));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM TaskItems"));
        Assert.Equal("0", await database.QueryTextAsync("SELECT COUNT(*) FROM Meetings"));
        Assert.Empty(await database.Meetings.GetAllAsync());
    }
}
