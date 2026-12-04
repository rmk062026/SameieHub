using SameieHub.Domain;

namespace SameieHub.Web.Components.Pages.Charging;

/// <summary>Norwegian explanations of the rules for meter readings that the domain reports as exceptions.</summary>
public static class ChargingErrorText
{
    public const string ReadAtMessage =
        "Tidspunktet kan ikke være i fremtiden, ikke før år 2000, og måleren kan ikke ha en annen avlesning på nøyaktig samme tidspunkt.";

    public const string ReasonRequired = "Skriv en begrunnelse. Den lagres i endringshistorikken.";

    public const string ReadingChanged = "Avlesningen er endret i mellomtiden. Last siden på nytt og prøv igjen.";

    public static string Sequence(MeterReadingSequenceException exception)
    {
        var time = ChargingText.Time(exception.NeighbourReadAt);
        var value = ChargingText.Kwh(exception.NeighbourKwh);

        return exception.IsLowerThanEarlier
            ? $"Målerstanden er lavere enn avlesningen {time} ({value}). Målerstanden kan ikke gå ned."
            : $"Målerstanden er høyere enn den senere avlesningen {time} ({value}). Målerstanden kan ikke gå ned.";
    }

    public const string ReplacementTime =
        "Avlesningen ble gjort ved et målerbytte, så tidspunktet kan ikke endres. Målerstanden og merknaden kan rettes.";

    public static string NotInService(MeterNotInServiceException exception)
    {
        if (exception.IsAnnulled)
        {
            return "Måleren ble registrert ved et målerbytte som er annullert, og kan ikke ha avlesninger.";
        }

        var from = exception.InstalledAt is { } installed ? $"fra {ChargingText.Time(installed)} " : string.Empty;
        var to = exception.RetiredAt is { } retired ? $"til {ChargingText.Time(retired)}" : "og fortsatt";

        return $"Måleren var ikke i drift på dette tidspunktet. Den var i drift {from}{to}.";
    }

    public static string Register(MeterRegisterProblem problem)
    {
        return problem switch
        {
            MeterRegisterProblem.MeterNotInService => "Måleren er allerede byttet ut eller annullert. Last siden på nytt.",
            MeterRegisterProblem.NotAfterInstallation => "Byttet må være etter at måleren ble tatt i bruk.",
            MeterRegisterProblem.ReadingsAtOrAfterReplacement =>
                "Den gamle måleren har en avlesning på eller etter byttetidspunktet. Kontroller tidspunktet, eller rett eller slett avlesningen først.",
            MeterRegisterProblem.SameSerialNumber => "Den nye måleren kan ikke ha samme serienummer som den gamle.",
            MeterRegisterProblem.SerialNumberInUse => "En annen måler i drift har dette serienummeret.",
            MeterRegisterProblem.AlreadyAnnulled => "Målerbyttet er allerede annullert.",
            MeterRegisterProblem.NewMeterReplaced => "Byttet kan ikke annulleres fordi måleren er byttet ut igjen. Annuller det siste byttet først.",
            MeterRegisterProblem.NewMeterHasReadings =>
                "Byttet kan ikke annulleres fordi den nye måleren har avlesninger som er registrert utenom selve byttet. " +
                "Er de feil, må du slette dem med begrunnelse først.",
            MeterRegisterProblem.ReadingsBeforeInstallation => "Måleren har avlesninger før dette tidspunktet.",
            MeterRegisterProblem.InstallationSetByReplacement => "Tidspunktet ble satt av et målerbytte og kan ikke endres.",
            MeterRegisterProblem.ExternalIdOverlap => "ID-en er allerede koblet til en måler i en overlappende periode.",
            MeterRegisterProblem.MeterLinkOverlap => "Måleren har allerede en kobling fra samme kilde i en overlappende periode.",
            MeterRegisterProblem.LinkStartsAfterReplacement => "Måleren har en kobling som starter på eller etter byttetidspunktet.",
            _ => "Koblingen er utenfor perioden måleren var i drift."
        };
    }

    public static string? ForReadingField(string? paramName)
    {
        return paramName switch
        {
            nameof(MeterReadingDetails.ReadAt) => ReadAtMessage,
            nameof(MeterReadingDetails.Kwh) => $"Målerstanden må være et tall fra 0 med høyst {MeterReading.KwhDecimals} desimaler.",
            nameof(MeterReadingRevision.Reason) => $"Begrunnelsen må fylles ut og kan ha maks {MeterReadingRevision.MaxReasonLength} tegn.",
            nameof(MeterReadingDetails.Notes) => $"Merknaden kan ha maks {MeterReading.MaxNotesLength} tegn.",
            _ => null
        };
    }
}
