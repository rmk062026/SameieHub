namespace SameieHub.Domain;

/// <summary>The meeting exactly as it was when it was approved. A version is never changed or deleted.</summary>
public class MeetingMinutesVersion
{
    public int Id { get; private set; }

    public int MeetingId { get; private set; }

    public int VersionNumber { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime ApprovedAt { get; private set; }

    /// <summary>A <see cref="MeetingSnapshot"/> as JSON.</summary>
    public string Content { get; private set; } = string.Empty;

    private MeetingMinutesVersion()
    {
    }

    public MeetingMinutesVersion(int meetingId, int versionNumber, DateTime approvedAt, string content)
    {
        TextRules.EnsurePositiveId(meetingId, nameof(meetingId));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(versionNumber);
        TextRules.EnsureUtc(approvedAt, nameof(approvedAt));
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        MeetingId = meetingId;
        VersionNumber = versionNumber;
        ApprovedAt = approvedAt;
        Content = content;
    }

    public void AssignId(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        if (Id != 0)
        {
            throw new InvalidOperationException($"Minutes version already has Id {Id}.");
        }

        Id = id;
    }

    public MeetingSnapshot ReadSnapshot()
    {
        return MeetingSnapshot.FromJson(Content);
    }
}
