# Mitt prosjekt: rolle, valg og bruk av AI

## Min rolle i SameieHub

SameieHub er et prosjekt jeg har valgt å utvikle som en del av C#-utdanningen hos Kodehode. Jeg ønsket å lage et program som faktisk kan brukes til å administrere et mindre sameie, og som jeg kan bygge videre på etter utdanningen.

Jeg har vært kravstiller og prosjekteier. Jeg har bestemt hvilke funksjoner programmet skal ha, hvordan de skal fungere, og hvilke krav som skal stilles til kvalitet og brukervennlighet. Jeg har prioritert rekkefølgen, delt arbeidet i milepæler, godkjent eller endret forslag og prøvd programmet selv. Utviklingen og arkitekturvalgene har jeg styrt med AI som hjelpemiddel.

Målet mitt har vært et fungerende system, samtidig som jeg lærer mer om C#, databaser, testing og hvordan delene i en applikasjon samarbeider.

## Arbeidsdelingen

| Hvem | Hva |
|---|---|
| Jeg | idé, behov og krav, domenekunnskap, prioriteringer, regler for arbeidet, godkjenninger, praktisk utprøving, statusreglene for møter (med veiledning) |
| Claude Code | det meste av implementeringen: C#- og Razor-kode, tester, migreringer, skript, installasjonsoppsett, CI og dokumentasjon |
| ChatGPT | sparring og planlegging, gjennomgang av tekniske løsninger, kodeveiledning og kodeeksempler |

I Git viser linjen `Co-Authored-By` hvilke commits Claude har bidratt til. Forfatterfeltet alene sier ikke hvem som har skrevet koden, fordi Claude Code committer fra min konto.

## Koden jeg har arbeidet med

I møteadministrasjonen hadde jeg en egen kodeoppgave: reglene for hvilke statusoverganger et møte kan ha, og vernet mot å endre godkjente og avlyste møter.

| | |
|---|---|
| Filer | `src/SameieHub.Domain/MeetingStatusRules.cs`<br>`tests/SameieHub.Tests/Domain/MeetingStatusRulesTests.cs` |
| Commit | [`73240b1`](https://github.com/rmk062026/SameieHub/commit/73240b1) på grenen `feature/meeting-management` |
| Tester | 44 beståtte testtilfeller for statusreglene; 1777 av 1777 tester bestått totalt |
| Bygg | `dotnet build SameieHub.slnx` bestått |

**Hvordan jeg jobbet:** jeg skrev koden inn i Visual Studio med kodeeksempler og faglig veiledning fra ChatGPT, gikk gjennom forklaringene og kjørte testene selv. Løsningen er altså ikke utviklet helt på egen hånd.

Grunnlaget var laget på forhånd: `enum`-en `MeetingStatus` og en beskrivelse av reglene og testene som skulle dekkes ([MEETING_STUDENT_TASK.md](MEETING_STUDENT_TASK.md)), begge skrevet av Claude. Reglene i beskrivelsen bygger på møtekravene jeg satte.

**Hva koden viser:**

- en statisk klasse uten tilstand i domenelaget
- `switch` på et par av verdier, `(from, to)`
- forskjellen på `Can…` (svarer) og `Ensure…` (stopper med unntak)
- kontroll av ugyldige `enum`-verdier med `Enum.IsDefined`
- `[Theory]` og `[InlineData]` for å teste alle 16 statuskombinasjonene

## Valg jeg har tatt

### Bestemt av meg

| Valg | Kilde |
|---|---|
| Hva programmet skal dekke, og hva som er utenfor første versjon | `CLAUDE.md`, `REQUIREMENTS.md` |
| Lokalt program som skal kunne kjøres uten utviklerverktøy og internett, med backup | `CLAUDE.md` |
| Personopplysninger bare i den lokale databasen | `CLAUDE.md` |
| Enkel arkitektur uten unødvendige lag, og kode en C#-student kan forstå | `CLAUDE.md` |
| Milepælsarbeid med stopp og godkjenning | `CLAUDE.md` |
| To eiere per boenhet | `MY_CONTRIBUTIONS.md`, commit `7015801` |
| Målerstrukturen for elbillading (hovedmåler, to skap, åtte undermålere) | `MY_CONTRIBUTIONS.md`, commit `72bca6c` |
| At den publiserte versjonen ikke skal kunne slå av tilgangsvernet | `WINDOWS_DISTRIBUTION_PLAN.md`, vedlegg D |
| Møtekravene: møtetyper, statuser, referatversjoner og vedtak | `MEETING_REQUIREMENTS.md`, del 1 |

Teknologistakken (C#/.NET 10, Blazor Server, SQLite, EF Core, xUnit og GitHub Actions) kom jeg frem til gjennom diskusjoner med ChatGPT (`MY_CONTRIBUTIONS.md`, del 4).

### Foreslått av AI og godkjent av meg

| Løsning | Hvorfor den er nyttig |
|---|---|
| Et repository-interface per entitet | domenet kan testes uten database |
| `IDbContextFactory` med en kortlevd `DbContext` | en Blazor-forbindelse lever lenge |
| `ON DELETE RESTRICT` | data slettes aldri stille |
| Regler i entitetene, `private set` | ett sted per regel |
| UTC for tidspunkt, `DateOnly` for datoer | riktig også ved sommertid |
| Engangskode og sesjonscookie i Windows-versjonen | bare min egen nettleser får tilgang |
| Backup med SQLites egen funksjon og gjenoppretting ved oppstart | databasen byttes aldri mens den er i bruk |
| Standardvalgene for møter (A1–A16) | gjør kravene konkrete nok til å bygge |

Mange mindre detaljvalg (klassenavn, testoppsett, skript) har Claude tatt uten at jeg har vurdert dem hver for seg. Dem har jeg godkjent samlet gjennom kontrollrapportene.

Begrunnelser og alternativer står i [KODEHODE_TECHNICAL_EXPLANATIONS.md](KODEHODE_TECHNICAL_EXPLANATIONS.md).

## Hvordan jeg har styrt og kontrollert AI

- **Faste regler** i `CLAUDE.md`: avgrensninger, kodestil, personvern, testkrav og GitHub-rutiner. Ingen nye pakker eller lag uten godkjenning.
- **Avgrensede oppdrag** med stoppunkt, der jeg godkjenner før neste steg.
- **Krav om bevis:** bygg, tester, CI, kontrollrapport og commit-hash.
- **Skille mellom testet og ikke testet**, se `RELEASE_CHECKLIST.md`.
- **Gjennomgang med ChatGPT** og praktisk utprøving.
- **Automatiske tester og CI** på hver push, og en test som vokter arkitekturen.

Oppdragene mine ble gitt i samtaler som ikke ligger i repoet. Det som kan kontrolleres her, er reglene, dokumentene, commit-historikken og CI.

## Eksempler på feilfunn og forbedringer

| Hva | Hva jeg gjorde | Kilde |
|---|---|---|
| Svak kontroll av demodatabasen, funnet i en gjennomgang med ChatGPT | prioriterte retting før videre arbeid | commit `dbd483a` |
| Elbillading gjemt i merknadsfeltet, og tungvint oppstart, oppdaget da jeg prøvde demoen | ba om en egen modul og enklere oppstart | commit `72bca6c`, `62f006b` |
| En vei rundt tilgangsvernet i Windows-versjonen | gjorde det til krav å tette den | commit `5c59b30` |
| En åpen side beholder tilgang etter at sesjonen er utløpt | krevde at det skulle stå som uløst til det faktisk er løst | `WINDOWS_ACCEPTANCE_REPORT.md`, del 3 |

## Læringsmål

Dette er områdene jeg arbeider med og skal kunne forklare:

- klasser, objekter, `private set` og konstruktører
- interfaces og Dependency Injection
- `async` og `await`
- tjenester og repositories
- EF Core, `DbContext`, migreringer og fremmednøkler
- dataflyten fra klikk til database
- enhetstester, integrasjonstester og Arrange–Act–Assert
- Git-grener, pull requests og CI
- statusreglene for møter og testene av dem

## Kjente begrensninger

- Én bruker, ingen innlogging, og databasen er ikke kryptert.
- En åpen forbindelse følger ikke sesjonsutløpet.
- Installasjonsfilen er ikke signert, og programmet er ikke prøvd på en ren Windows-maskin eller av andre brukere.
- Møteadministrasjonen er ikke ferdig: statusreglene finnes, men møter kan ikke registreres ennå.
- Jeg har skrevet en liten del av koden og har mer å lære av resten.

## Videreutvikling

Ferdigstille møteadministrasjonen, binde hver forbindelse til sesjonen, teste på ren maskin, signere installasjonen, prøve programmet med et styre, og skrive mer av koden selv.

## Kort presentasjon (2–3 minutter)

> «SameieHub er et lokalt program for et lite sameie, med boenheter, styresaker, oppgaver og elbillading. Jeg laget det som C#-prosjekt hos Kodehode, og jeg ønsker å bruke det videre.
>
> Jeg har bestemt hva programmet skal gjøre, satt regler for hvordan det skal bygges, godkjent hver milepæl og prøvd resultatet. Kunnskapen om ladeanlegget kommer fra meg.
>
> Det meste av koden er skrevet av Claude Code, og jeg har brukt ChatGPT til planlegging og veiledning. Selv har jeg arbeidet med statusreglene for møter og testene til dem, med kodeeksempler og veiledning fra ChatGPT.
>
> Kvaliteten har jeg kontrollert med faste regler, automatiske tester og CI. Det har avdekket svakheter, noen er rettet, og noen står fortsatt som kjente begrensninger.»
