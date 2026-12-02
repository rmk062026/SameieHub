using SameieHub.Domain;

namespace SameieHub.Web.Components.Pages.Meetings;

/// <summary>The Norwegian words for the meeting values.</summary>
public static class MeetingText
{
    public static string TypeText(MeetingType type)
    {
        return type == MeetingType.OwnersMeeting ? "Årsmøte / sameiermøte" : "Styremøte";
    }

    public static string StatusText(MeetingStatus status)
    {
        return status switch
        {
            MeetingStatus.Planned => "Planlagt",
            MeetingStatus.Held => "Gjennomført",
            MeetingStatus.Approved => "Godkjent",
            _ => "Avlyst"
        };
    }

    public static string AgendaStatusText(AgendaItemStatus status)
    {
        return status switch
        {
            AgendaItemStatus.Handled => "Behandlet",
            AgendaItemStatus.Postponed => "Utsatt",
            _ => "Ikke behandlet"
        };
    }

    public static string AttendanceText(AttendanceStatus attendance)
    {
        return attendance switch
        {
            AttendanceStatus.Present => "Til stede",
            AttendanceStatus.Absent => "Fraværende",
            AttendanceStatus.ByProxy => "Ved fullmakt",
            _ => "Ikke registrert"
        };
    }

    public static string ResultText(DecisionResult result)
    {
        return result switch
        {
            DecisionResult.Adopted => "Vedtatt",
            DecisionResult.Rejected => "Avvist",
            DecisionResult.Withdrawn => "Trukket",
            _ => "Ikke avgjort"
        };
    }

    public static string? VoteText(int? votesFor, int? against, int? abstained)
    {
        if (votesFor == null && against == null && abstained == null)
        {
            return null;
        }

        return $"For {votesFor?.ToString() ?? "–"}, mot {against?.ToString() ?? "–"}, avholdende {abstained?.ToString() ?? "–"}";
    }

    public static string WhenText(DateOnly date, TimeOnly? startTime)
    {
        var text = Shared.NorwegianDateFormat.Date(date);

        return startTime == null ? text : $"{text} kl. {startTime.Value:HH\\:mm}";
    }
}
