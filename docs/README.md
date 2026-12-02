# Dokumentasjon

Indeks over dokumentene i `docs/`. Den korte oversikten over prosjektet står i [../README.md](../README.md), og arbeidsreglene for AI-agenten i [../CLAUDE.md](../CLAUDE.md).

## Anbefalt leserekkefølge (for å forstå og kunne presentere prosjektet)

| # | Dokument | Les det for å … |
|---|---|---|
| 1 | [../README.md](../README.md) | få det raske overblikket og status |
| 2 | [PROJECT_STRUCTURE.md](PROJECT_STRUCTURE.md) | vite hva som ligger hvor, og hvorfor det er fire prosjekter |
| 3 | [ARCHITECTURE_EXPLAINED.md](ARCHITECTURE_EXPLAINED.md) | forstå hvordan delene samarbeider, fra klikk til database |
| 4 | [CODE_WALKTHROUGH.md](CODE_WALKTHROUGH.md) | lese den faktiske C#-koden linje for linje |
| 5 | [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md) | kunne forklare *hvorfor* valgene ble tatt, med alternativer |
| 6 | [DEMO.md](DEMO.md) | kjøre demoen med fiktive data |
| 7 | [MY_CONTRIBUTIONS.md](MY_CONTRIBUTIONS.md) | gjennomgå prosjektfortellingen (roller, arkitekturbidrag og læringsmål) og kontrollere at den stemmer med egne erfaringer |
| 8 | [PRESENTATION_GUIDE.md](PRESENTATION_GUIDE.md) | forberede presentasjon og øve på spørsmål |

## Prosjektdokumentasjon som er skrevet underveis (historisk)

Disse ble skrevet i samme endring som koden, milepæl for milepæl, og beskriver hva som ble gjort og hvorfor *da*. De er ikke omskrevet i ettertid.

| Dokument | Innhold |
|---|---|
| [REQUIREMENTS.md](REQUIREMENTS.md) | Krav, regler per område og avgrensninger |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Arkitektur, beslutninger og regler per milepæl (M1–M4E-A) |
| [UI_DESIGN.md](UI_DESIGN.md) | Sider, ruter og designregler |
| [TESTING.md](TESTING.md) | Teststrategi og hva testene dekker |
| [DEVELOPMENT.md](DEVELOPMENT.md) | Kommandoer, database, git-arbeidsflyt, hvordan legge til et felt |
| [DEMO.md](DEMO.md) | Demodatabasen, kommandoer og sikkerhetsregler |
| [BRUKERVEILEDNING.md](BRUKERVEILEDNING.md) | Installere, bruke, sikkerhetskopiere, oppdatere og avinstallere SameieHub (for brukere) |
| [RELEASE_PROCESS.md](RELEASE_PROCESS.md) | Hvordan en utgivelse bygges, testes og godkjennes |
| [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) | Status per utgivelseskriterium: bestått, ikke bestått, ikke testet |
| [WINDOWS_ACCEPTANCE_REPORT.md](WINDOWS_ACCEPTANCE_REPORT.md) | Akseptansekontroll av Windows-distribusjonen: hva som er prøvd, ikke prøvd, sesjonsproblemet (rettet 1. desember 2026) og oppskrift for ren maskin |
| [TEST_AUDIT.md](TEST_AUDIT.md) | Revisjon av testpakken og plan for forbedring (M4T) |
| [REDESIGN_PLAN.md](REDESIGN_PLAN.md) | Plan for å forenkle brukeropplevelsen (M5D, gjennomført) |
| [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md) | Plan for selvstendig Windows-versjon: arkitekturvalg, oppstart og avslutning, sikkerhet, lagring, installasjon og milepæler (M8; planen med vedlegg om gjennomføringen) |
| [USABILITY_REVIEW.md](USABILITY_REVIEW.md) | Brukervennlighet, antakelser om det første sameiet og anbefalinger (M4T-P1.2) |

## For innleveringen

| Dokument | Innhold |
|---|---|
| [KODEHODE_TECHNICAL_EXPLANATIONS.md](KODEHODE_TECHNICAL_EXPLANATIONS.md) | Teknologier, valg, dataflyt, øvingsspørsmål og demonstrasjonsplan |
| [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md) | Mermaid-diagrammer: arkitektur, dataflyt, database, brukerflyt, møter, Windows, backup og CI |
| [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md) | Min korte, personlige beskrivelse av prosjektet, min rolle og bruken av AI |

## Møteadministrasjon

| Dokument | Innhold |
|---|---|
| [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md) | Avklarte krav, standardvalg og datamodell for møtemodulen (MM0) |
| [MEETING_STUDENT_TASK.md](MEETING_STUDENT_TASK.md) | Studentens reserverte kodeoppgave: kontrakt for statusregler og tester |
| [MEETING_MODULE_LEARNING_GUIDE.md](MEETING_MODULE_LEARNING_GUIDE.md) | Læringsguide: C#/.NET-konseptene med eksempler fra koden, øvelser og kontrollspørsmål |
| [MEETING_MODULE_ARCHITECTURE.md](MEETING_MODULE_ARCHITECTURE.md) | Faktisk arkitektur og dataflyt, og hvordan en ny modul kobles inn |
| [MEETING_MODULE_IMPLEMENTATION_PLAN.md](MEETING_MODULE_IMPLEMENTATION_PLAN.md) | Utviklingsrutine, foreslått faglig struktur, milepæler og åpne beslutninger |
| [MEETING_MODULE_REFERENCE.md](MEETING_MODULE_REFERENCE.md) | Fil-for-fil-oversikt over eksisterende kode som forbilde |

## Status

- Ferdig gjennom alle lag: boenheter, styresaker, oppgaver, oversikt, elbillading, demodata, sikkerhetskopi og gjenoppretting, og Windows-installasjon.
- Møteadministrasjonen er ferdig på grenen `feature/meeting-management`, men ikke flettet til `main`.
- Ikke gjort: test på ren maskin, signert installasjon og utgivelse. Videre arbeid står i [ROADMAP.md](ROADMAP.md).
- `MEETING_MODULE_*`-dokumentene ble skrevet som forberedelse **før** møtemodulen ble laget, og beskriver ikke resultatet.
