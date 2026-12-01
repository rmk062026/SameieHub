# SameieHub

![CI](https://github.com/rmk062026/SameieHub/actions/workflows/ci.yml/badge.svg)

Et lokalt administrasjonsprogram for små sameier. Prosjektet er min innlevering i C#/.NET hos Kodehode, og jeg ønsker å bygge videre på det etterpå. Det er laget med C#, .NET 10, Blazor (Interactive Server), Entity Framework Core og SQLite.

## Funksjoner

| Område | Innhold |
|---|---|
| Oversikt | Forfalte og åpne oppgaver, åpne styresaker, kommende saker med møtedato og status for elbillading |
| Boenheter | Register med opptil to eiere, søk, deaktivering og trygg sletting |
| Styresaker | Status, prioritet, vedtak med vedtaksdato og kobling til boenhet og oppgaver |
| Møter | Styremøter og årsmøter med agenda, deltakere, referat, forslag og vedtak, godkjenning og låsing, bevarte referatversjoner og oppfølgingsoppgaver |
| Oppgaver | Oppgaver og vedlikehold med frist, ansvarlig og status |
| Elbillading | Hovedmåler og undermålere, manuelle avlesninger, historikk med korrigering og avstemming |
| Sikkerhetskopi | Lage og gjenopprette sikkerhetskopi av hele databasen |

Møtedelen ligger på grenen `feature/meeting-management` og er ikke flettet til `main` ennå.

## Kom i gang

For utvikling trengs .NET 10 SDK.

```powershell
dotnet build SameieHub.slnx
```

```powershell
dotnet test SameieHub.slnx
```

```powershell
dotnet run --project src/SameieHub.Web
```

`dotnet run` bruker den ordinære databasen og har **ingen tilgangsbeskyttelse**. Det er ment for utvikling.

## Demo

En fiktiv demodatabase (Fiktivdalen Sameie) viser programmet med eksempeldata. Dobbeltklikk `scripts\Start-demo.cmd` (krever .NET 10 SDK). Den ordinære databasen berøres ikke. Se [docs/DEMO.md](docs/DEMO.md).

## Windows-versjonen

Installasjonsfilen bygges med `scripts\Build-Installer.ps1` og trenger ikke .NET på maskinen. Windows-versjonen lytter bare på `127.0.0.1` og gir tilgang til nettleseren den selv åpner. Den er testet automatisk og av Claude Code på utviklingsmaskinen, men **ikke på en ren maskin eller av andre brukere**. Installasjonsfilen er ikke signert, databasen er ikke kryptert, og det er ikke laget noen utgivelse.

- [Brukerveiledning](docs/BRUKERVEILEDNING.md)
- [Utgivelsesprosess](docs/RELEASE_PROCESS.md) og [sjekkliste](docs/RELEASE_CHECKLIST.md)

## Arkitektur

Fire prosjekter: `Domain` (entiteter, regler og tjenester), `Infrastructure` (EF Core og SQLite), `Web` (Blazor og oppstart) og `Tests`. Avhengighetene går innover mot `Domain`.

- [Systemdiagrammer](docs/SYSTEM_DIAGRAMS.md)
- [Teknologivalg og alternativer](docs/KODEHODE_TECHNICAL_EXPLANATIONS.md)
- [Arkitekturen forklart](docs/ARCHITECTURE_EXPLAINED.md)

## Min rolle og bruken av AI

Jeg har vært prosjektets kravstiller, beslutningstaker og arkitekturansvarlige. Jeg har bestemt krav, funksjoner, prioriteringer og design, prøvd programmet og fulgt opp GitHub og kvaliteten. Arkitekturvalgene har jeg tatt med teknisk veiledning og støtte fra AI.

Claude Code har skrevet det meste av koden. Mitt eget kodearbeid er `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs`, med veiledning og kodeeksempler fra ChatGPT. Se [min beskrivelse av rollen](docs/PROJECT_OWNERSHIP_AND_AI.md).

## Dokumentasjon

Indeks og anbefalt leserekkefølge: [docs/README.md](docs/README.md). Planer etter innleveringen: [docs/ROADMAP.md](docs/ROADMAP.md).
