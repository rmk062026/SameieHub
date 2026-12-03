# Dokumentasjon

Indeks over dokumentasjonen i SameieHub. Start med [README](../README.md): hva programmet er, hvordan du starter det, og hvilke begrensninger det har.

**Status 2. desember 2026:** boenheter, styresaker, oppgaver, elbillading, møter, oversikt, demo, sikkerhetskopi og gjenoppretting og Windows-versjon med installasjonsfil er implementert og ligger på `main`. Det er ikke laget noen utgivelse, installasjonsfilen er ikke signert, og den er ikke prøvd på en ren maskin.

## Bruk

| Dokument | Innhold |
|---|---|
| [BRUKERVEILEDNING.md](BRUKERVEILEDNING.md) | installere, bruke alle områdene, sikkerhetskopiere, oppdatere og avinstallere |
| [DEMO.md](DEMO.md) | demoen med et fiktivt sameie: start, innhold og nullstilling |

## Teknisk dokumentasjon

Anbefalt rekkefølge for å forstå programmet:

| # | Dokument | Innhold |
|---|---|---|
| 1 | [ARCHITECTURE_EXPLAINED.md](ARCHITECTURE_EXPLAINED.md) | hvordan delene samarbeider, fra klikk til database |
| 2 | [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md) | diagrammer: arkitektur, dataflyt, database, møter, Windows, sikkerhetskopi og CI |
| 3 | [PROJECT_STRUCTURE.md](PROJECT_STRUCTURE.md) | hva som ligger hvor |
| 4 | [CODE_WALKTHROUGH.md](CODE_WALKTHROUGH.md) | sentral C#-kode forklart |
| 5 | [TESTING.md](TESTING.md) | testtyper, CI og hva som er prøvd |
| 6 | [DEVELOPMENT.md](DEVELOPMENT.md) | kommandoer, database, Git og Windows-bygging |
| | [UI_DESIGN.md](UI_DESIGN.md) | sider, ruter og designregler |
| | [RELEASE_PROCESS.md](RELEASE_PROCESS.md) og [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) | bygging av en utgivelse og status per kriterium |

## Prosjektdokumentasjon

| Dokument | Innhold |
|---|---|
| [REQUIREMENTS.md](REQUIREMENTS.md) | krav og regler per område |
| [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md) | krav, valg og datamodell for møtene |
| [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md) | valgene, med fordeler, ulemper og alternativer |
| [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md) | min rolle og bruken av AI, kort |
| [MY_CONTRIBUTIONS.md](MY_CONTRIBUTIONS.md) | mine bidrag, milepælene og læringsmålene |

## Presentasjon

| Dokument | Innhold |
|---|---|
| [PRESENTATION_GUIDE.md](PRESENTATION_GUIDE.md) | introduksjon, demonstrasjon og øvingsspørsmål |
| [KODEHODE_TECHNICAL_EXPLANATIONS.md](KODEHODE_TECHNICAL_EXPLANATIONS.md) | teknologiene og valgene forklart, med flere spørsmål |

## Videreutvikling

| Dokument | Innhold |
|---|---|
| [V2_PLAN.md](V2_PLAN.md) | utviklingsplan for SameieHub 2.0: kartlegging, strømavregning, datamodell, synkronisering, sikkerhet og milepælene M0–M7, med status |
| [ROADMAP.md](ROADMAP.md) | veikartet kort |
| [LADEAVLESNING_INTEGRATION.md](LADEAVLESNING_INTEGRATION.md) | integrasjonsdesign mot appen Ladeavlesning: dataformat, mapping, import (M5), synkronisering (M7), trusselmodell, valgfritt antall undermålere (M2) og beslutninger |

Milepæl M1 (trygt utviklingsgrunnlag) er flettet. M2–M7, med import og synkronisering, er ikke implementert.

## Historikk

Disse beskriver planer, vurderinger og status **da de ble skrevet**. De er beholdt for sporbarhet og er ikke omskrevet. Gjeldende status står i dokumentene over.

| Dokument | Innhold |
|---|---|
| [ARCHITECTURE.md](ARCHITECTURE.md) | beslutningslogg milepæl for milepæl (har også prosedyren for en uavklart gjenoppretting) |
| [REDESIGN_PLAN.md](REDESIGN_PLAN.md) | plan og gjennomføring av forenklet brukergrensesnitt (M5D) |
| [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md) | analyse, plan og vedlegg for Windows-versjonen (M8) |
| [MEETING_MODULE_IMPLEMENTATION_PLAN.md](MEETING_MODULE_IMPLEMENTATION_PLAN.md) | plan skrevet før møtemodulen |
| [MEETING_STUDENT_TASK.md](MEETING_STUDENT_TASK.md) | kontrakten for statusreglene, min kodeoppgave |
| [historikk/MEETING_MODULE_ARCHITECTURE.md](historikk/MEETING_MODULE_ARCHITECTURE.md) | arkitekturen slik den var før møtemodulen |
| [historikk/MEETING_MODULE_REFERENCE.md](historikk/MEETING_MODULE_REFERENCE.md) | kodereferanse brukt som forberedelse |
| [historikk/MEETING_MODULE_LEARNING_GUIDE.md](historikk/MEETING_MODULE_LEARNING_GUIDE.md) | læringsguide skrevet som forberedelse |
| [historikk/TESTLOGG.md](historikk/TESTLOGG.md) | testnotater per milepæl |
| [historikk/TEST_AUDIT.md](historikk/TEST_AUDIT.md) | revisjon av testpakken (M4T) |
| [historikk/USABILITY_REVIEW.md](historikk/USABILITY_REVIEW.md) | brukervennlighetsgjennomgang (M4T) |
| [historikk/WINDOWS_ACCEPTANCE_REPORT.md](historikk/WINDOWS_ACCEPTANCE_REPORT.md) | akseptansekontroll av Windows-versjonen |

Prosjektreglene som AI-agenten har arbeidet etter, ligger i [../CLAUDE.md](../CLAUDE.md).
