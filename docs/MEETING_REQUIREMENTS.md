# Møteadministrasjon: krav og datamodell (MM0)

Skrevet 1. desember 2026. Kravene i del 1 er prosjekteierens. Standardvalgene i del 3 er foreslått av Claude for å komme i mål, og kan endres av prosjekteieren før den delen implementeres. **Status 1. desember 2026:** modulen er implementert på grenen `feature/meeting-management` (se del 6). Den er ikke flettet til `main` og ikke utgitt.

**Mål:** en sammenhengende, leveringsklar SameieHub innen **fredag 4. desember 2026**. Få funksjoner som virker, ikke flest mulig.

## 1. Avklarte krav

- Styremøter og årsmøter/sameiermøter.
- Agenda med punktstatusene **Ikke behandlet**, **Behandlet** og **Utsatt**.
- Deltakere med navn, rolle, fremmøte og stemmerett.
- Referat per agendapunkt og et samlet referat.
- Flere forslag/vedtak per agendapunkt.
- Vedtak kan være selvstendige eller knyttet til en styresak.
- Registrering av resultat og stemmetall.
- Møtestatuser: **Planlagt**, **Gjennomført**, **Godkjent**, **Avlyst**.
- Kontrollert gjenåpning, og godkjente referatversjoner bevares.
- Oppfølgingsoppgaver knyttet til vedtak.
- Eksisterende møte- og vedtaksdata bevares.

## 2. Bevaring av eksisterende data

Dagens møte- og vedtaksdata ligger på styresakene: `BoardCase.MeetingDate`, `Decision` og `DecisionDate`.

- Møtemodulen **endrer, flytter eller sletter ikke** disse kolonnene.
- Migreringen er **bare tillegg**: nye tabeller. Ingen eksisterende tabell endres.
- Det lages **ingen møter automatisk** ut fra gamle møtedatoer (det ville vært å finne på data).
- Et vedtak i et møte **skriver ikke over** vedtaket på styresaken. Styresaken viser vedtakene fra møter i tillegg til sitt eget felt.
- Dashbordets «Kommende saker med møtedato» beholdes.

Med disse valgene finnes det **ingen kjente spørsmål som kan føre til datatap**. Å senere slå sammen eller fjerne de gamle feltene er et eget valg og krever ny godkjenning.

## 3. Standardvalg og antakelser

| # | Valg | Begrunnelse |
|---|---|---|
| A1 | Møtetyper: `BoardMeeting` (styremøte) og `OwnersMeeting` (årsmøte/sameiermøte) | Dekker kravet uten flere typer |
| A2 | Møtet har dato (påkrevd), valgfritt klokkeslett og sted | Et planlagt møte er et klokkeslett på veggen, så det lagres som norsk lokal tid (`DateOnly` + `TimeOnly?`) uten UTC-omregning |
| A3 | Statusregler og redigeringsvern: se [MEETING_STUDENT_TASK.md](MEETING_STUDENT_TASK.md) | Studentens del |
| A4 | Godkjenning har ingen andre forutsetninger enn statusovergangen | Holder v1 enkel; legges ev. til senere etter avtale |
| A5 | Hver gang et møte godkjennes, lagres en uforanderlig referatversjon (tekst), nummerert 1, 2, … | «Bevaring av godkjente versjoner» |
| A6 | Gjenåpning er overgangen Godkjent → Gjennomført, etter bekreftelse. Gamle versjoner beholdes og kan leses | Kontrollert gjenåpning |
| A7 | Deltakere er fritekstnavn og fritekstrolle, uten kobling til boenhet eller et personregister | Samme mønster som `TaskItem.AssignedTo`; færrest mulig personopplysninger |
| A8 | Fremmøte: Ikke registrert, Til stede, Fraværende, Ved fullmakt | Fullmakt er vanlig i sameiermøter |
| A9 | Vedtaksresultat: Ikke avgjort, Vedtatt, Avvist, Trukket | |
| A10 | Stemmetall (for, mot, avholdende) er valgfrie, ikke negative, og kontrolleres **ikke** mot antall stemmeberettigede | Stemmeregler (flertall, eierbrøk) varierer og er utenfor v1 |
| A11 | Bare Planlagte og Avlyste møter uten godkjente versjoner kan slettes | Ingen godkjent historikk kan forsvinne |
| A12 | En styresak som er brukt i et møte, kan ikke slettes (`Restrict`) | Samme regel som for oppgaver |
| A13 | Oppfølgingsoppgave kobles til vedtaket i en egen koblingstabell. Slettes oppgaven, fjernes **bare koblingen** | Da endres ikke dagens oppgavetabell. Unntaket fra «aldri cascade» gjelder kun koblingsraden |
| A14 | Eget menypunkt «Møter» etter «Styresaker», rute `/moter` | Menytesten som i dag forbyr «møte», endres bevisst |
| A15 | Sikkerhetskopien tar med de nye tabellene automatisk. Antall møter vises i sammenligningen før gjenoppretting | |
| A16 | Møter i dashbordet og i demoen er **valgfritt** og tas sist | Kan kuttes uten å miste noe nødvendig |

**Utenfor v1:** innkalling og e-post, vedlegg og dokumentarkiv, signering, eierbrøk og stemmeberegning, utskrift/PDF, maler, møteserier.

**Personvern:** deltakernavn, referat og forslag finnes bare i den lokale databasen. Aldri i logger, tester, demodata (utover tydelig fiktive navn) eller commits.

## 4. Datamodell

```mermaid
erDiagram
    Meeting ||--o{ AgendaItem : har
    Meeting ||--o{ MeetingAttendee : har
    Meeting ||--o{ MeetingMinutesVersion : bevarer
    AgendaItem ||--o{ MeetingDecision : har
    BoardCase |o--o{ AgendaItem : "valgfri kobling"
    BoardCase |o--o{ MeetingDecision : "valgfri kobling"
    MeetingDecision ||--o{ DecisionFollowUp : har
    TaskItem ||--o| DecisionFollowUp : "følger opp"
```

Alle tider (`CreatedAt`, `UpdatedAt`, `ApprovedAt`) er UTC. `enum` lagres som tekst. Lengdegrenser håndheves i domenet. Entitetene har ingen navigasjonsegenskaper; koblinger er id-er.

| Tabell | Felt | Regler |
|---|---|---|
| `Meetings` | `Id`, `Type` (`MeetingType`), `Title` (påkrevd, 200), `Date`, `StartTime?`, `Location?` (200), `Status` (`MeetingStatus`), `Minutes?` (samlet referat, 8000), `CreatedAt`, `UpdatedAt` | Ny møte er `Planned` |
| `AgendaItems` | `Id`, `MeetingId`, `Position`, `Title` (påkrevd, 200), `Description?` (4000), `Status` (`AgendaItemStatus`: `NotHandled`, `Handled`, `Postponed`), `Minutes?` (4000), `BoardCaseId?` | `Position` ≥ 1, holdes fortløpende av tjenesten (ingen unik indeks, fordi to punkter bytter plass i samme lagring) |
| `MeetingAttendees` | `Id`, `MeetingId`, `Name` (påkrevd, 100), `Role?` (100), `Attendance` (`NotRegistered`, `Present`, `Absent`, `ByProxy`), `HasVotingRight` | |
| `MeetingDecisions` | `Id`, `AgendaItemId`, `Proposal` (påkrevd, 4000), `Result` (`NotDecided`, `Adopted`, `Rejected`, `Withdrawn`), `VotesFor?`, `VotesAgainst?`, `VotesAbstained?`, `BoardCaseId?` | Stemmetall ≥ 0 |
| `MeetingMinutesVersions` | `Id`, `MeetingId`, `VersionNumber`, `ApprovedAt`, `Content` | Unik (`MeetingId`, `VersionNumber`); endres og slettes aldri |
| `DecisionFollowUps` | `MeetingDecisionId`, `TaskItemId` | Nøkkel på begge; `TaskItemId` unik |

**Fremmednøkler:** alle `RESTRICT`, unntatt `DecisionFollowUps.TaskItemId` og `.MeetingDecisionId` (`CASCADE` av koblingsraden, A13). Sletting av et møte som kan slettes (A11), sletter agenda, deltakere og vedtak i **én transaksjon** i repositoryet.

**Migrering:** `AddMeetings` lager bare de seks tabellene over. `Content` i en referatversjon er møtet lagret som JSON (`MeetingSnapshot`), slik det så ut ved godkjenningen.

## 5. Arbeidsdeling

| Del | Hvem | Når (forslag) |
|---|---|---|
| MM0: krav og datamodell | Claude (dette dokumentet), godkjennes av eieren | 1. desember |
| Statusregler, redigeringsvern og xUnit-testene | **Jeg**, med ChatGPT som veileder. Ferdig 1. desember (`73240b1`) | 1.–2. desember |
| Resten av modulen (entiteter, tjeneste, lagring, migrering, UI, tester) | Claude, godkjent 1. desember. Implementert 1. desember | 1.–3. desember |
| Kontroll, dokumentasjon, innlevering | Begge | 4. desember |

**Kuttrekkefølge ved tidsnød:** først dashbord og demo (A16), så oppfølgingsoppgaver, så stemmetall. Statusregler, referat, agenda, vedtak og bevaring av data kuttes ikke.

## 6. Implementert (1. desember 2026)

Generert av Claude på grenen `feature/meeting-management`, med prosjekteierens godkjenning. `MeetingStatusRules` og testene for den er mine og er ikke endret.

| Del | Hvor |
|---|---|
| Entiteter og referatversjon | `src/SameieHub.Domain/Meeting*.cs`, `AgendaItem*.cs`, `Decision*.cs` |
| Tjeneste og repositorykontrakt | `MeetingService`, `IMeetingRepository` |
| Lagring og migrering | `EfMeetingRepository`, `AddMeetings` |
| Sider | `src/SameieHub.Web/Components/Pages/Meetings/`, og «Behandlet i møter» på styresaken |

**Valg tatt under implementeringen (kan endres):**

- Oppfølgingsoppgave kan lages for et **vedtatt** forslag når møtet er **Gjennomført** eller **Godkjent**. Det endrer ikke møtet eller den godkjente versjonen.
- Oppgaven får vedtakets styresak hvis det ikke er valgt en annen.
- Fjernes et agendapunkt, fjernes også forslagene under det (etter bekreftelse).

**Ikke gjort:** møter på dashbordet og i demodataene (A16, valgfritt), utskrift og PDF.
