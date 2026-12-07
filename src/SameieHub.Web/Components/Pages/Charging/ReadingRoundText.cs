using SameieHub.Domain;

namespace SameieHub.Web.Components.Pages.Charging;

/// <summary>Norwegian texts for the reading rounds and for the reasons the domain gives when it refuses a change.</summary>
public static class ReadingRoundText
{
    public static string Status(ReadingRoundStatus status)
    {
        return status switch
        {
            ReadingRoundStatus.Draft => "Utkast",
            ReadingRoundStatus.Completed => "Fullført",
            _ => "Avbrutt"
        };
    }

    public static string StatusCssClass(ReadingRoundStatus status)
    {
        return status switch
        {
            ReadingRoundStatus.Draft => "status-in-progress",
            ReadingRoundStatus.Completed => "status-decided",
            _ => "status-closed"
        };
    }

    /// <summary>The round that the key figures show: the open draft, otherwise the latest completed round. Null when there is none.</summary>
    public static ReadingRoundOverview? FigureRound(IReadOnlyList<ReadingRoundOverview> rounds)
    {
        return rounds.FirstOrDefault(round => round.Round.IsDraft)
            ?? rounds.FirstOrDefault(round => round.Round.Status == ReadingRoundStatus.Completed);
    }

    public static string FigureLabel(ReadingRoundOverview round)
    {
        return round.Round.IsDraft ? "Avlesningsrunde pågår" : "Siste avlesningsrunde";
    }

    public static string FigureValue(ReadingRoundOverview round)
    {
        return round.Round.IsDraft ? $"{round.ReadCount} av {round.ExpectedCount}" : Status(round.Round.Status);
    }

    public static string FigureHint(ReadingRoundOverview round)
    {
        if (!round.Round.IsDraft)
        {
            return ChargingText.Time(round.Round.ReadAt);
        }

        return round.MissingCount == 0 ? "Alle er avlest" : $"{round.MissingCount} mangler";
    }

    public static string Href(ReadingRound round) => $"/elbillading/runder/{round.PublicId}";

    /// <summary>The meter in a table: its name, and the cabinet for a sub meter.</summary>
    public static string MeterLabel(Meter meter)
    {
        return meter.IsMain ? meter.Name : $"{meter.Name} (skap {meter.CabinetNumber})";
    }

    public static string Line(ReadingRoundLineState state)
    {
        return state switch
        {
            ReadingRoundLineState.Read => "Avlest",
            ReadingRoundLineState.DeletedAfterwards => "Slettet etter at runden var avsluttet",
            ReadingRoundLineState.DeletedWithTheRound => "Slettet ved avbrudd",
            ReadingRoundLineState.KeptOutsideTheRound => "Beholdt som egen avlesning",
            _ => "Mangler"
        };
    }

    public static string Problem(ReadingRoundProblem problem)
    {
        return problem switch
        {
            ReadingRoundProblem.AnotherRoundIsOpen => "En annen runde er fortsatt et utkast. Fullfør eller avbryt den først.",
            ReadingRoundProblem.ReadAtIsTaken => "Det finnes allerede en runde med dette tidspunktet. Åpne den i stedet, eller velg et annet tidspunkt.",
            ReadingRoundProblem.RoundCompleted => "Runden er fullført og kan ikke endres. Rett en avlesning med begrunnelse på måleren.",
            ReadingRoundProblem.RoundCancelled => "Runden er avbrutt og kan ikke endres.",
            ReadingRoundProblem.ChangedInTheMeantime =>
                "Runden er endret i en annen fane eller et annet vindu. Siden er hentet på nytt. Kontroller den og prøv igjen. Ingenting er lagret.",
            ReadingRoundProblem.MeterNotExpected => "Måleren skal ikke leses av i denne runden. Siden er hentet på nytt.",
            ReadingRoundProblem.AlreadyRegistered => "Måleren har allerede en avlesning i runden. Den er ikke registrert på nytt.",
            ReadingRoundProblem.ReadingExistsOutsideTheRound =>
                "Måleren har allerede en avlesning på dette tidspunktet utenfor runden. Knytt den til runden, eller slett den med begrunnelse først.",
            ReadingRoundProblem.ReadingCannotBeLinked => "Avlesningen kan ikke knyttes til runden. Siden er hentet på nytt.",
            ReadingRoundProblem.NotAllRead => "Alle forventede målere må være avlest først.",
            ReadingRoundProblem.UnexpectedReadings => "Runden har avlesninger for målere som ikke skulle leses av.",
            ReadingRoundProblem.SetupMismatch => "Antall undermålere stemmer ikke med oppgitt antall på dette tidspunktet.",
            _ => "Verdiene er ikke kontrollert ennå."
        };
    }

    public static string Blocker(ReadingRoundOverview overview, ReadingRoundProblem problem)
    {
        return problem switch
        {
            ReadingRoundProblem.NotAllRead =>
                $"{overview.MissingCount} av {overview.ExpectedCount} målere mangler avlesning. Ingenting estimeres, og en manglende avlesning regnes aldri som 0 kWh.",
            ReadingRoundProblem.UnexpectedReadings =>
                "Runden har avlesninger for målere som ikke skulle leses av på dette tidspunktet. Slett dem med begrunnelse, eller avbryt runden.",
            ReadingRoundProblem.SetupMismatch =>
                $"Det er {overview.SetupCheck.ExpectedPlaces} undermålere i runden, men oppgitt antall på dette tidspunktet er {overview.SetupCheck.Setup?.SubMeterCount}. "
                + "Rett antallet under Anlegg, eller kontroller laderne.",
            ReadingRoundProblem.NotChecked => "Verdiene er ikke kontrollert mot målerne. Kontroller dem, og marker runden som kontrollert.",
            _ => Problem(problem)
        };
    }
}
