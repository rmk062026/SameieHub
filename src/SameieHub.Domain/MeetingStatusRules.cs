
namespace SameieHub.Domain;

// Felles regler for alle møter. Klassen er statisk fordi
// reglene ikke trenger egen tilstand eller databasetilgang.
public static class MeetingStatusRules
{
    public static bool CanChange(MeetingStatus from, MeetingStatus to)
    {
        if (!Enum.IsDefined(from))
            throw new ArgumentOutOfRangeException(nameof(from));

        if (!Enum.IsDefined(to))
            throw new ArgumentOutOfRangeException(nameof(to));

        return (from, to) switch
        {
            (MeetingStatus.Planned, MeetingStatus.Held) => true,
            (MeetingStatus.Planned, MeetingStatus.Cancelled) => true,

            (MeetingStatus.Held, MeetingStatus.Approved) => true,
            (MeetingStatus.Held, MeetingStatus.Planned) => true,

            (MeetingStatus.Approved, MeetingStatus.Held) => true,

            (MeetingStatus.Cancelled, MeetingStatus.Planned) => true,

            _ => false
        };
    }

    // Brukes når en ugyldig overgang skal stoppe handlingen,
    // i stedet for at kalleren må huske å kontrollere en bool.
    public static void EnsureCanChange(MeetingStatus from, MeetingStatus to)
    {
        if (!CanChange(from, to))
        {
            throw new InvalidOperationException(
                $"Cannot change meeting status from {from} to {to}.");
        }
    }

    public static bool CanEdit(MeetingStatus status)
    {
        if (!Enum.IsDefined(status))
            throw new ArgumentOutOfRangeException(nameof(status));

        // Godkjente og avlyste møter må låses for redigering.
        return status is MeetingStatus.Planned or MeetingStatus.Held;
    }

    public static void EnsureCanEdit(MeetingStatus status)
    {
        if (!CanEdit(status))
        {
            throw new InvalidOperationException(
                $"Cannot edit a meeting with status {status}.");
        }
    }
}
