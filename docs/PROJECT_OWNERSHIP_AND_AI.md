# Prosjekteierskap og AI-assistert utvikling

Skrevet 1. desember 2026 av Claude Code, ut fra prosjektets dokumenter, Git-historikk og oppdragene i utviklingssamtalene. Dette dokumentet er et **grunnlag**. Prosjekteieren må lese det, rette det som ikke stemmer, og bare presentere det som er riktig.

> **Kort sagt:** prosjekteieren har definert hva som skulle bygges, stilt krav, godkjent milepæler og styrt AI-agentene. **Claude Code har skrevet programkoden, testene og dokumentasjonen.** Prosjekteieren har per 1. desember **ikke skrevet noen C#-kode** i programmet. En avgrenset del (statusregler for møter) skal prosjekteieren skrive selv.

## Hvor sikre er opplysningene

| Merke | Betyr |
|---|---|
| **[Repo]** | Kan etterprøves i repoet (dokument eller commit) |
| **[Oppdrag]** | Står i et oppdrag eller svar i utviklingssamtalen. Samtalene ligger **ikke** i repoet, så andre kan ikke kontrollere dem uten at eieren viser dem |
| **[Etterpå]** | Faglig begrunnelse skrevet i ettertid, ikke en historisk beslutning |

**Om Git-historikken:** alle commits har prosjekteierens konto (`rmk062026`) som forfatter, fordi agenten committet fra eierens maskin. Forfatterfeltet viser derfor **ikke** hvem som skrev koden. `Co-Authored-By`-linjen viser AI-bidraget: 108 av 110 commits per 27. november. De to uten er de to første (`27453b3`, `fb713d2`).

## 1. Prosjektidé og mål

- Et lokalt administrasjonsprogram for et lite sameie (selveide boliger i tomannsboliger), med boenheter, styresaker, oppgaver og elbillading. **[Repo]** `CLAUDE.md`, `REQUIREMENTS.md`.
- Tre formål: Kodehode-innlevering i C#/.NET, et brukbart produkt og et porteføljeprosjekt. **[Repo]** `CLAUDE.md`.
- Krav fra start: må kunne kjøres uten Visual Studio, SDK og internett; backup er obligatorisk; personopplysninger bare lokalt. **[Repo]** `CLAUDE.md`.

## 2. Roller

| Rolle | Hvem | Hva |
|---|---|---|
| Prosjekteier, kravstiller | Eieren | mål, behov, krav, avgrensninger, prioritering, godkjenning |
| Beslutningstaker | Eieren | godkjenner eller endrer forslag, bestemmer rekkefølge og stoppunkter |
| Arkitekturansvar | Eieren, med forslag fra AI | vurderer og godkjenner struktur og teknologivalg (`MY_CONTRIBUTIONS.md`, del 3) |
| Sparring og veiledning | ChatGPT | planlegging, formulering av oppdrag, gjennomgang, undervisning |
| Implementering | Claude Code | kode, tester, dokumentasjon, manuelle prøver, commits |

«Arkitekturansvarlig» betyr her at eieren **tar ansvaret for og godkjenner** valgene. Det betyr ikke at eieren har funnet på mønstrene eller skrevet dem.

## 3. Hvem tok hvilke beslutninger

| Beslutning | Hvem | Kilde |
|---|---|---|
| Teknologistakk (.NET 10, Blazor Server, SQLite, EF Core, xUnit, GitHub Actions) | Eier (diskutert med ChatGPT) | **[Repo]** `CLAUDE.md`, `MY_CONTRIBUTIONS.md` 4 |
| Tre lag, ingen unødvendige lag eller abstraksjoner | Eier (regel) | **[Repo]** `CLAUDE.md` |
| Kodestil: enkel C# for en nybegynner | Eier (regel) | **[Repo]** `CLAUDE.md` |
| Milepælsarbeid med stopp og godkjenning | Eier | **[Repo]** `CLAUDE.md` |
| To eiere per boenhet | Eier (behov) | **[Repo]** `MY_CONTRIBUTIONS.md` 10; commit `7015801` |
| Målerstruktur: hovedmåler, to skap, åtte undermålere | Eier (domenekunnskap) | **[Repo]** `MY_CONTRIBUTIONS.md` 6; commit `72bca6c` |
| Repository per entitet, `IDbContextFactory`, `RESTRICT`, regler i entiteter | Foreslått og implementert av Claude innenfor eierens regler, godkjent gjennom milepæler | **[Repo]** `ARCHITECTURE.md`, `DESIGN_DECISIONS.md` |
| Redesign av grensesnittet (R0–R7) | Eier godkjente plan | **[Repo]** `REDESIGN_PLAN.md`; commits `12f721e`, `5096640`–`f373965` |
| Windows-distribusjon: alternativ A, D1–D12 | Eier godkjente med presiseringer | **[Repo]** `WINDOWS_DISTRIBUTION_PLAN.md` (statuslinjen og beslutningstabellen) |
| Ingen måte å slå av tilgangsvakten i den publiserte filen | Eier gjorde det til krav i M8-4 | **[Oppdrag]**; **[Repo]** vedlegg D.1, commit `5c59b30` |
| Møtekravene (typer, statuser, referatversjoner) | Eier | **[Oppdrag]** 1. desember; **[Repo]** `MEETING_REQUIREMENTS.md` del 1 |
| Standardvalgene for møter (A1–A16) | **Foreslått av Claude**, gjelder til eieren endrer dem | **[Repo]** `MEETING_REQUIREMENTS.md` del 3 |
| Studenten skriver statusreglene selv; tidsbegrenset unntak | Eier | **[Repo]** `CLAUDE.md` |

Mange tekniske detaljvalg (klassenavn, feilhåndtering, testoppsett, skriptene) er tatt av Claude uten at eieren har vurdert dem hver for seg. De er godkjent samlet gjennom milepælsrapporter.

## 4. Teknologivalg og alternativer

Se den fulle tabellen i [KODEHODE_TECHNICAL_EXPLANATIONS.md](KODEHODE_TECHNICAL_EXPLANATIONS.md), del 25, som skiller dokumenterte begrunnelser fra dem som er utledet i ettertid. De viktigste:

| Valg | Alternativer nevnt i prosjektet | Begrunnelse i ettertid **[Etterpå]** |
|---|---|---|
| Blazor Server | WebAssembly, MAUI/WPF **[Repo]** | ingen API, tjenester brukes direkte |
| SQLite + EF Core | JSON-filer, SQL Server **[Repo]** | én fil, relasjoner, migreringer |
| Tre lag | ett prosjekt **[Repo]** | testbare regler |
| Inno Setup | andre pakkemåter i planen **[Repo]** | installasjon uten administrator |

## 5. Hvordan AI-agentene ble styrt og kontrollert

1. **Faste regler** i `CLAUDE.md`: avgrensninger, kodestil, personvern, testkrav, GitHub-konto, forbud mot nye pakker og lag uten godkjenning. **[Repo]**
2. **Avgrensede oppdrag** med eksplisitte forbud og stoppunkt («stopp og vent på godkjenning»). **[Oppdrag]**
3. **Krav om bevis:** build, tester, CI, kontrollrapport, commit-hash. **[Repo]** `CLAUDE.md`
4. **Krav om ærlighet:** skille mellom testet og ikke testet, ikke kalle noe ferdig som ikke er prøvd. **[Oppdrag]**; **[Repo]** `RELEASE_CHECKLIST.md`
5. **Uavhengig kontroll:** gjennomgang med ChatGPT og praktisk prøving av programmet. **[Repo]** `MY_CONTRIBUTIONS.md` 9
6. **Tekniske sperrer:** automatiske tester og CI på hver push, arkitekturtest. **[Repo]**

**Begrensning i kontrollen:** eieren har ikke gått gjennom all kode linje for linje. Testene er skrevet av samme agent som koden.

## 6. Akseptansekriterier, feilfunn og korrigeringer

| Eksempel | Kriterium eller funn | Resultat | Kilde |
|---|---|---|---|
| Demodata | ChatGPT fant svak kontroll av databasebane og av komplett seeding; eieren prioriterte retting | rettet | **[Repo]** `MY_CONTRIBUTIONS.md` 9; commit `dbd483a` |
| Brukeropplevelse | eieren prøvde demoen: lading lå i merknadsfelt, oppstart via PowerShell var tungvint | egen lademodul; dobbeltklikk-start | **[Repo]** `MY_CONTRIBUTIONS.md` 9; commit `62f006b` |
| Gjenoppretting | uavklart tilstand måtte stoppe programmet | rettet og bevist med sjekksummer | **[Repo]** commit `bba9657` |
| Windows-sikkerhet (M8-4) | «ingen miljøvariabel skal kunne slå av vakten» | rettet og testet mot installert fil | **[Repo]** vedlegg D, commit `5c59b30` |
| Ren maskin (D12) | krav før reell distribusjon | **ikke oppfylt**, står åpent | **[Repo]** `RELEASE_CHECKLIST.md` |
| Sesjonsutløp | funnet i sluttkontrollen; eieren krevde at det ikke ble markert løst | utredet, **ikke løst** | **[Repo]** `WINDOWS_ACCEPTANCE_REPORT.md` 3 |
| Arbeidsdeling for møter | eieren ville skrive kode selv, deretter tidsbegrenset unntak med reservert del | gjelder til 4. desember | **[Repo]** `CLAUDE.md` |

## 7. Hvilken kode er AI-implementert

**All eksisterende C#- og Razor-kode, alle 1733 tester, migreringene, skriptene, installasjonsoppsettet, CI-arbeidsflytene og dokumentasjonen**, unntatt eventuelle filer fra de to første commitene (opprettet som prosjektfiler). `MeetingStatus` (en `enum` med fire verdier) på møtegrenen er også laget av Claude.

## 8. Hvilken kode har studenten skrevet

**Per 1. desember 2026: ingen.**

Planlagt: `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs` (se [MEETING_STUDENT_TASK.md](MEETING_STUDENT_TASK.md)). Fyll ut **etter** at det er gjort:

| Felt | Fylles ut av eieren |
|---|---|
| Filer jeg skrev | |
| Commit-hash | |
| Antall tester jeg skrev | |
| Hjelp jeg fikk (forklaringer, hint, kopiert kode) | |
| Det jeg ikke forstår ennå | |

## 9. Hva studenten har lært og kan forklare

Claude kan **ikke** vite hva eieren har lært. Læringsmålene står i `MY_CONTRIBUTIONS.md` del 11, som selv sier at de er mål og ikke en påstand om at alt beherskes. Kryss av **bare** det du kan forklare uten å lese:

- [ ] Klasser, objekter, `private set` og konstruktører
- [ ] Interfaces og Dependency Injection
- [ ] `async` / `await`
- [ ] Repository og tjeneste, og hvorfor de er adskilt
- [ ] EF Core, `DbContext` og migreringer
- [ ] Fremmednøkler og `RESTRICT`
- [ ] Hele veien fra klikk til database (diagram 2)
- [ ] Enhetstest mot integrasjonstest, og Arrange–Act–Assert
- [ ] Git-gren, pull request og CI
- [ ] Mine egne statusregler og testene

## 10. Begrensninger og videreutvikling

- **Programmet:** én bruker, ingen innlogging, ukryptert database, kjent sesjonsbegrensning, usignert installasjon, ikke prøvd på ren maskin eller av ekte brukere.
- **Arbeidsmåten:** rask fremdrift ga mye kode eieren må lære i etterkant (`MY_CONTRIBUTIONS.md` 13). Eldre dokumenter er delvis utdaterte.
- **Videre:** ferdigstille møtemodulen, binde forbindelser til sesjonen, teste på ren maskin, signere installasjonen, brukerteste med et styre, mer egenskrevet kode.

## 11. Forslag til kort presentasjon (2–3 minutter)

> «SameieHub er et lokalt program for et lite sameie, med boenheter, styresaker, oppgaver og elbillading.
> Jeg har vært prosjekteier: jeg har bestemt hva som skulle bygges, satt regler for hvordan, godkjent hver milepæl og prøvd resultatet. Kunnskapen om det fysiske ladeanlegget er min.
> Koden er skrevet av en AI-agent, Claude Code. Jeg har brukt ChatGPT til planlegging og forklaringer.
> Kontrollen har vært faste regler, automatiske tester, CI og krav om å si hva som ikke er testet. Det fant blant annet en vei rundt tilgangsvernet, som ble tettet, og en svakhet ved sesjonsutløp, som fortsatt står åpen.
> Selv har jeg skrevet … *(bare det som er sant)*.
> Det viktigste jeg har lært er …»

**Ikke si:** «jeg har programmert SameieHub», «jeg designet arkitekturen alene» eller «alt er testet».
