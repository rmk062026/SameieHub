namespace SameieHub.Domain;

public record MeetingAttendeeDetails
{
    public required string Name { get; init; }

    /// <summary>For example the chair or an owner. Free text.</summary>
    public string? Role { get; init; }

    public AttendanceStatus Attendance { get; init; } = AttendanceStatus.NotRegistered;

    public bool HasVotingRight { get; init; }
}
