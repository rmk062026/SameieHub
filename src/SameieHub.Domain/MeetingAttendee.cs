namespace SameieHub.Domain;

/// <summary>A person at a meeting. Only the name and role are stored, as free text.</summary>
public class MeetingAttendee
{
    public const int MaxNameLength = 100;
    public const int MaxRoleLength = 100;

    public int Id { get; private set; }

    public int MeetingId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Role { get; private set; }

    public AttendanceStatus Attendance { get; private set; }

    public bool HasVotingRight { get; private set; }

    private MeetingAttendee()
    {
    }

    public MeetingAttendee(int meetingId, MeetingAttendeeDetails details)
    {
        TextRules.EnsurePositiveId(meetingId, nameof(meetingId));

        MeetingId = meetingId;
        Update(details);
    }

    public void AssignId(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        if (Id != 0)
        {
            throw new InvalidOperationException($"Attendee already has Id {Id}.");
        }

        Id = id;
    }

    public void Update(MeetingAttendeeDetails details)
    {
        var name = TextRules.NormalizeRequired(details.Name, MaxNameLength, nameof(details.Name));
        var role = TextRules.NormalizeOptional(details.Role, MaxRoleLength, nameof(details.Role));
        if (!Enum.IsDefined(details.Attendance))
        {
            throw new ArgumentOutOfRangeException(nameof(details.Attendance), "Attendance is not valid.");
        }

        Name = name;
        Role = role;
        Attendance = details.Attendance;
        HasVotingRight = details.HasVotingRight;
    }

    public MeetingAttendeeDetails ToDetails()
    {
        return new MeetingAttendeeDetails { Name = Name, Role = Role, Attendance = Attendance, HasVotingRight = HasVotingRight };
    }
}
