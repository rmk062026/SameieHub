using System.ComponentModel.DataAnnotations;
using SameieHub.Domain;

namespace SameieHub.Web.Components.Pages.Meetings;

public class MeetingFormModel
{
    [Required(ErrorMessage = "Tittelen må fylles ut.")]
    public string Title { get; set; } = string.Empty;

    public MeetingType Type { get; set; } = MeetingType.BoardMeeting;

    [Required(ErrorMessage = "Velg en dato.")]
    public DateOnly? Date { get; set; }

    public TimeOnly? StartTime { get; set; }

    public string? Location { get; set; }

    public static MeetingFormModel From(Meeting meeting)
    {
        return new MeetingFormModel
        {
            Title = meeting.Title,
            Type = meeting.Type,
            Date = meeting.Date,
            StartTime = meeting.StartTime,
            Location = meeting.Location
        };
    }

    public MeetingDetails ToDetails()
    {
        return new MeetingDetails
        {
            Title = Title,
            Type = Type,
            Date = Date!.Value,
            StartTime = StartTime,
            Location = Location
        };
    }
}
