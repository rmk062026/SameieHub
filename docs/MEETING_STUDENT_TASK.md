# Studentens kodeoppgave: statusregler for møter

> **Historisk (1. desember 2026):** skrevet som forberedelse før møtemodulen ble implementert. Den ferdige løsningen er beskrevet i [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md).

Dette er **din** del av møtemodulen. Du skriver koden og testene selv, med ChatGPT som lærer. Claude skriver verken regelklassen eller testene. Koden blir en ekte del av programmet: all endring av møter skal gå gjennom den.

Dokumentet er en **kontrakt**: det sier hva som skal skje, ikke hvordan du skriver det.

## 1. Filer

| Fil | Du gjør |
|---|---|
| `src/SameieHub.Domain/MeetingStatusRules.cs` | **Oppretter** |
| `tests/SameieHub.Tests/Domain/MeetingStatusRulesTests.cs` | **Oppretter** |
| `src/SameieHub.Domain/MeetingStatus.cs` | Finnes på grenen (laget av Claude). Les, men endre ikke uten å si fra |

Ingen andre filer skal endres. Ingen registrering i Dependency Injection, ingen database og ingen UI.

## 2. Signaturer

Navnerom `SameieHub.Domain`. Klassen er statisk, for reglene har ingen tilstand.

```csharp
public static class MeetingStatusRules
{
    public static bool CanChange(MeetingStatus from, MeetingStatus to);
    public static void EnsureCanChange(MeetingStatus from, MeetingStatus to);
    public static bool CanEdit(MeetingStatus status);
    public static void EnsureCanEdit(MeetingStatus status);
}
```

| Metode | Skal |
|---|---|
| `CanChange` | svare `true` bare for tillatte overganger i tabellen under |
| `EnsureCanChange` | gjøre ingenting når overgangen er tillatt, ellers kaste `InvalidOperationException` |
| `CanEdit` | svare om innholdet i et møte med denne statusen kan endres |
| `EnsureCanEdit` | gjøre ingenting når det kan endres, ellers kaste `InvalidOperationException` |

## 3. Reglene

**Statusoverganger** (rad = fra, kolonne = til):

| fra \ til | `Planned` | `Held` | `Approved` | `Cancelled` |
|---|---|---|---|---|
| `Planned` (Planlagt) | nei | **ja** | nei | **ja** |
| `Held` (Gjennomført) | **ja** (feilregistrert) | nei | **ja** | nei |
| `Approved` (Godkjent) | nei | **ja** (gjenåpning) | nei | nei |
| `Cancelled` (Avlyst) | **ja** (angre avlysning) | nei | nei | nei |

- **Samme status til samme status er ikke en overgang** (`false`). Den som kaller, hopper over kallet når statusen ikke endres.
- **Redigering:** `Planned` og `Held` kan redigeres. `Approved` og `Cancelled` kan ikke. Et godkjent møte må gjenåpnes først. (Avlyst som «låst» er en antakelse. Vil du ha det annerledes, si fra **før** du skriver testene.)
- **Ugyldige verdier:** verdiene i `MeetingStatus` starter på 1, som i de andre `enum`-ene. En tallverdi som ikke finnes (for eksempel `default(MeetingStatus)`, altså 0, eller `(MeetingStatus)99`), skal i alle fire metodene gi `ArgumentOutOfRangeException`. Det gjelder begge parameterne i `CanChange`.
- Meldingene i unntakene er engelske og uten personopplysninger.

## 4. Testene du skal skrive

I `MeetingStatusRulesTests`, med xUnit og navnemønsteret `Metode_Situasjon_ForventetResultat`:

1. Hver av de tillatte overgangene gir `true`.
2. Hver av de ulovlige overgangene gir `false`, **inkludert** de fire «samme til samme». Til sammen skal alle 16 kombinasjonene være dekket.
3. `EnsureCanChange` kaster ikke for en tillatt overgang.
4. `EnsureCanChange` kaster `InvalidOperationException` for en ulovlig overgang.
5. `CanEdit` for alle fire statusene.
6. `EnsureCanEdit` kaster ikke for redigerbare statuser, og kaster for `Approved` og `Cancelled`.
7. Ugyldig `enum`-verdi gir `ArgumentOutOfRangeException` i alle fire metodene.
8. Et godkjent møte kan **ikke** redigeres, men kan gå til `Held` (gjenåpning), og `Held` kan redigeres igjen.

Teori du trenger: `[Fact]`, `[Theory]` med `[InlineData]`, `Assert.True/False`, `Assert.Throws<T>`, Arrange–Act–Assert, `switch`-uttrykk, `Enum.IsDefined`. Forbilder å **lese**: `BoardCase.ChangeStatus` og `tests/SameieHub.Tests/Domain/BoardCaseTests.cs`. Se også [læringsguiden](historikk/MEETING_MODULE_LEARNING_GUIDE.md), del 4 og 5.

## 5. Hvordan resten av systemet kaller koden din

Dette bygger Claude senere (etter ny godkjenning). Du trenger ikke lage det.

| Hvem | Kaller |
|---|---|
| `Meeting.ChangeStatus(newStatus, now)` | returnerer straks hvis statusen er den samme, ellers `EnsureCanChange(Status, newStatus)` før noe endres |
| Alle metoder som endrer møtet, agendaen, deltakerne, referatet eller vedtakene | `EnsureCanEdit(Status)` først |
| Møtesidene | `CanChange` for å vise bare lovlige handlinger, `CanEdit` for å skjule redigering |
| Tjenesten og sidene | fanger `InvalidOperationException` og viser en norsk melding |

Når et møte går til `Approved`, lagrer tjenesten en referatversjon. Det er ikke en del av oppgaven din.

## 6. Arbeidsflyt

```powershell
git fetch
```
```powershell
git switch feature/meeting-management
```
```powershell
dotnet test SameieHub.slnx --filter "FullyQualifiedName~MeetingStatusRulesTests"
```

Skriv testen først, se den feile (en manglende klasse gir en byggfeil: det er første «rødt»), skriv koden, få grønt. Før commit:

```powershell
dotnet build SameieHub.slnx
```
```powershell
dotnet test SameieHub.slnx
```

Commit **uten** AI-medforfatter når du har skrevet koden selv:

```powershell
git add src/SameieHub.Domain/MeetingStatusRules.cs tests/SameieHub.Tests/Domain/MeetingStatusRulesTests.cs
```
```powershell
git commit -m "feat: statusregler og redigeringsvern for møter"
```
```powershell
git push
```

Har ChatGPT **generert** kode du har kopiert inn, skal det stå i commit-meldingen, for eksempel med en ekstra `-m "AI-bidrag: … generert av ChatGPT og kopiert inn."`. Forklaringer, hint og feilsøkingshjelp trenger ikke det.

CI kjører på pushen gjennom utkastet til pull request.

## 7. Ferdig når

- [ ] De to filene finnes og følger signaturene.
- [ ] Alle reglene i del 3 har tester (del 4).
- [ ] `dotnet build` uten advarsler, `dotnet test` grønn (1733 eksisterende tester pluss dine).
- [ ] Committet av deg, pushet, og CI grønn.
- [ ] Du kan forklare hver linje: hvorfor reglene ligger i domenet, hva `Ensure…` tilfører utover `Can…`, og hva en `[Theory]` gjør.

## 8. Slik bruker du ChatGPT

Lim inn dette dokumentet. Be om forklaringer og **hint før løsning**. Vis din egen kode og feilmeldingen når du står fast. Be ChatGPT stille deg kontrollspørsmål før dere går videre.
