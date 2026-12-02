using SameieHub.Domain;

namespace SameieHub.Web.Components.Pages.Meetings;

/// <summary>Norwegian messages for the rules of the meeting classes. The keys are <see cref="ArgumentException.ParamName"/>.</summary>
public static class MeetingFieldMessages
{
    private static readonly Dictionary<string, string> Messages = new()
    {
        ["Title"] = $"Tittelen må fylles ut og kan ha maks {Meeting.MaxTitleLength} tegn.",
        ["Date"] = "Velg en dato mellom 2000 og 2100.",
        ["Type"] = "Velg møtetype.",
        ["Location"] = $"Stedet kan ha maks {Meeting.MaxLocationLength} tegn.",
        ["Minutes"] = "Referatet er for langt.",
        ["Description"] = $"Beskrivelsen kan ha maks {AgendaItem.MaxDescriptionLength} tegn.",
        ["Name"] = $"Navnet må fylles ut og kan ha maks {MeetingAttendee.MaxNameLength} tegn.",
        ["Role"] = $"Rollen kan ha maks {MeetingAttendee.MaxRoleLength} tegn.",
        ["Proposal"] = $"Forslaget må fylles ut og kan ha maks {MeetingDecision.MaxProposalLength} tegn.",
        ["VotesFor"] = "Stemmetall kan ikke være negative.",
        ["VotesAgainst"] = "Stemmetall kan ikke være negative.",
        ["VotesAbstained"] = "Stemmetall kan ikke være negative.",
        ["BoardCaseId"] = "Styresaken finnes ikke lenger."
    };

    public static bool TryGet(string? fieldName, out string message)
    {
        message = string.Empty;

        return fieldName != null && Messages.TryGetValue(fieldName, out message!);
    }
}
