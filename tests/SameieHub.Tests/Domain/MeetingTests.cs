using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

public class MeetingTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = Start.AddHours(2);

    private static MeetingDetails Details(string title = "Styremøte i desember") =>
        new() { Title = title, Date = new DateOnly(2026, 12, 10) };

    private static Meeting NewMeeting() => new(Details(), Start);

    private static Meeting ApprovedMeeting()
    {
        var meeting = NewMeeting();
        meeting.ChangeStatus(MeetingStatus.Held, Start);
        meeting.ChangeStatus(MeetingStatus.Approved, Start);

        return meeting;
    }

    [Fact]
    public void Constructor_RequiredValues_CreatesAPlannedBoardMeeting()
    {
        var meeting = new Meeting(Details("  Styremøte  "), Start);

        Assert.Equal("Styremøte", meeting.Title);
        Assert.Equal(MeetingType.BoardMeeting, meeting.Type);
        Assert.Equal(MeetingStatus.Planned, meeting.Status);
        Assert.Null(meeting.StartTime);
        Assert.Null(meeting.Location);
        Assert.Null(meeting.Minutes);
        Assert.Equal(Start, meeting.CreatedAt);
        Assert.Equal(Start, meeting.UpdatedAt);
        Assert.True(meeting.CanBeEdited);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_MissingTitle_Throws(string title)
    {
        var exception = Assert.ThrowsAny<ArgumentException>(() => new Meeting(Details(title), Start));

        Assert.Equal(nameof(MeetingDetails.Title), exception.ParamName);
    }

    [Fact]
    public void Constructor_InvalidValues_NameTheProperty()
    {
        var tooLong = Assert.ThrowsAny<ArgumentException>(() => new Meeting(Details(new string('a', Meeting.MaxTitleLength + 1)), Start));
        var badDate = Assert.ThrowsAny<ArgumentException>(() => new Meeting(Details() with { Date = new DateOnly(1999, 12, 31) }, Start));
        var badType = Assert.ThrowsAny<ArgumentException>(() => new Meeting(Details() with { Type = (MeetingType)99 }, Start));
        var badLocation = Assert.ThrowsAny<ArgumentException>(() => new Meeting(Details() with { Location = new string('a', Meeting.MaxLocationLength + 1) }, Start));

        Assert.Equal("Title", tooLong.ParamName);
        Assert.Equal("Date", badDate.ParamName);
        Assert.Equal("Type", badType.ParamName);
        Assert.Equal("Location", badLocation.ParamName);
    }

    [Fact]
    public void Constructor_CreatedAtNotUtc_Throws()
    {
        Assert.Throws<ArgumentException>(() => new Meeting(Details(), new DateTime(2026, 12, 1)));
    }

    [Fact]
    public void UpdateDetails_OneInvalidValue_ChangesNothing()
    {
        var meeting = NewMeeting();

        Assert.ThrowsAny<ArgumentException>(() => meeting.UpdateDetails(Details("Nytt navn") with { Date = new DateOnly(2200, 1, 1) }, Later));

        Assert.Equal("Styremøte i desember", meeting.Title);
        Assert.Equal(new DateOnly(2026, 12, 10), meeting.Date);
    }

    [Fact]
    public void UpdateDetails_PlannedMeeting_ChangesValuesAndTime()
    {
        var meeting = NewMeeting();

        meeting.UpdateDetails(Details("Årsmøte") with { Type = MeetingType.OwnersMeeting, StartTime = new TimeOnly(18, 0), Location = "Fellesrommet" }, Later);

        Assert.Equal("Årsmøte", meeting.Title);
        Assert.Equal(MeetingType.OwnersMeeting, meeting.Type);
        Assert.Equal(new TimeOnly(18, 0), meeting.StartTime);
        Assert.Equal("Fellesrommet", meeting.Location);
        Assert.Equal(Later, meeting.UpdatedAt);
    }

    [Fact]
    public void ApprovedMeeting_RefusesEveryChange_AndKeepsItsValues()
    {
        var meeting = ApprovedMeeting();

        Assert.False(meeting.CanBeEdited);
        Assert.Throws<InvalidOperationException>(() => meeting.UpdateDetails(Details("Endret"), Later));
        Assert.Throws<InvalidOperationException>(() => meeting.UpdateMinutes("Endret", Later));
        Assert.Throws<InvalidOperationException>(() => meeting.MarkChanged(Later));
        Assert.Equal("Styremøte i desember", meeting.Title);
        Assert.Null(meeting.Minutes);
        Assert.Equal(Start, meeting.UpdatedAt);
    }

    [Fact]
    public void ReopenedMeeting_CanBeChangedAgain()
    {
        var meeting = ApprovedMeeting();

        meeting.ChangeStatus(MeetingStatus.Held, Later);
        meeting.UpdateMinutes("  Rettet referat  ", Later);

        Assert.Equal("Rettet referat", meeting.Minutes);
    }

    [Fact]
    public void ChangeStatus_NotAllowed_ThrowsAndKeepsTheStatus()
    {
        var meeting = NewMeeting();

        Assert.Throws<InvalidOperationException>(() => meeting.ChangeStatus(MeetingStatus.Approved, Later));

        Assert.Equal(MeetingStatus.Planned, meeting.Status);
        Assert.Equal(Start, meeting.UpdatedAt);
    }

    [Fact]
    public void ChangeStatus_SameStatus_DoesNothing()
    {
        var meeting = NewMeeting();

        meeting.ChangeStatus(MeetingStatus.Planned, Later);

        Assert.Equal(Start, meeting.UpdatedAt);
    }

    [Fact]
    public void UpdateMinutes_TooLong_ThrowsAndChangesNothing()
    {
        var meeting = NewMeeting();

        var exception = Assert.ThrowsAny<ArgumentException>(() => meeting.UpdateMinutes(new string('a', Meeting.MaxMinutesLength + 1), Later));

        Assert.Equal(nameof(Meeting.Minutes), exception.ParamName);
        Assert.Equal(Start, meeting.UpdatedAt);
    }
}
