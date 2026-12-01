namespace SameieHub.Domain;

/// <summary>Links a task to the meeting decision it follows up. A task follows up at most one decision.</summary>
public class DecisionFollowUp
{
    public int MeetingDecisionId { get; private set; }

    public int TaskItemId { get; private set; }

    private DecisionFollowUp()
    {
    }

    public DecisionFollowUp(int meetingDecisionId, int taskItemId)
    {
        TextRules.EnsurePositiveId(meetingDecisionId, nameof(meetingDecisionId));
        TextRules.EnsurePositiveId(taskItemId, nameof(taskItemId));

        MeetingDecisionId = meetingDecisionId;
        TaskItemId = taskItemId;
    }
}
