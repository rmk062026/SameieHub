# Testing

Hvordan SameieHub testes, hva som er prøvd, og hva som ikke er prøvd. Status gjelder 2. desember 2026. Den detaljerte loggen per milepæl står i [historikk/TESTLOGG.md](historikk/TESTLOGG.md).

## Kjøre testene

```powershell
dotnet test SameieHub.slnx
```

```powershell
dotnet test SameieHub.slnx --filter "FullyQualifiedName~MeetingStatusRules"
```

Testene trenger bare .NET 10 SDK (og internett første gang, for NuGet-pakkene). De bruker midlertidige databaser og fiktive data, aldri den ordinære databasen eller demoen.

## Testtypene

1847 automatiske tester i ett prosjekt, `tests/SameieHub.Tests` (xUnit 2.9.3 og bUnit 2.15.2).

| Mappe | Antall | Hva som er ekte | Eksempler |
|---|---|---|---|
| `Domain/` | 721 | entiteter og tjenester, med fake repositories | `TaskItemTests`, `ChargingReconcilerTests`, `MeetingStatusRulesTests` |
| `Infrastructure/` | 372 | SQLite-filer, ekte migreringer, filsystem | `TaskItemRelationTests`, `MeetingPersistenceTests`, `DatabaseRestoreTests` |
| `Web/` | 513 | Razor-komponenter rendret uten nettleser (bUnit) | `TaskListTests`, `MeetingPagesTests`, `BackupPageTests` |
| `Startup/` | 239 | oppstart, Windows-modus og tilgangsvern, delvis mot en ekte lokal server | `AccessGuardTests`, `WindowsStartupTests`, `SessionCircuitHandlerTests` |
| `Architecture/` | 2 | prosjektreferansene | `DependencyDirectionTests` |

Antallet viser ikke hvor godt testene dekker virkelig bruk.

## Prinsipper

- **TDD for forretningslogikk:** test først, se den feile av riktig grunn, implementer, rydd.
- **Ekte SQLite i integrasjonstestene**, ikke EF InMemory, som ikke håndhever fremmednøkler. `SqliteTestDatabase` lager en egen fil per test, kjører migreringene og kan simulere omstart (`RestartAsync`) eller en eldre skjemaversjon.
- **Fakes i stedet for mock-bibliotek.** Fakes kan simulere feil, men beviser ikke SQL, transaksjoner eller fremmednøkler. Det gjør bare testene mot SQLite. Tilbakerulling testes ved at en trigger i testdatabasen får SQLite til å avbryte midt i en operasjon.
- **Styrt tid** med `ManualTimeProvider`, blant annet rundt midnatt og sommertid.
- **Navn:** `Metode_Scenario_ForventetResultat`.

## Møtedelen

| Fil | Dekker |
|---|---|
| `Domain/MeetingStatusRulesTests` | statusoverganger og redigeringsvern, 44 testtilfeller (prosjekteierens egne) |
| `Domain/MeetingTests`, `MeetingPartsTests` | validering av møtet og delene |
| `Domain/MeetingServiceTests` | låsing, referatversjoner, rekkefølge og oppfølging |
| `Infrastructure/MeetingPersistenceTests` | lagring, omstart, fremmednøkler og migrering uten datatap |
| `Web/MeetingPagesTests` | sidene |

## GitHub Actions

`.github/workflows/ci.yml` kjører ved push til `main` og på pull requests, på en Windows-maskin hos GitHub.

| Jobb | Kontrollerer |
|---|---|
| `build-and-test` | bygg og alle testene i Release |
| `windows-package` | publiserer programmet og kjører `Test-WindowsPackage.ps1` (93 kontroller) |
| `windows-installer` | bygger installasjonsfiler og kjører `Test-Installer.ps1` (63 kontroller) og `Test-InterruptedUpdate.ps1` (15 kontroller) |

Windows-skriptene er beskrevet i [DEVELOPMENT.md](DEVELOPMENT.md). `Test-Installer.ps1` installerer og avinstallerer på ekte og nekter å kjøre hvis SameieHub allerede er installert.

## Manuelt prøvd

| Hvem | Hva |
|---|---|
| Prosjekteieren | sikkerhetskopi og gjenoppretting i en vanlig nettleser (virket); oppstart av demoen; opprettet møte og agendapunkter, endret en agendatittel og flyttet punkter |
| Claude Code (styrt nettleser, midlertidige databaser med fiktive data) | møteflyten med godkjenning, låsing, gjenåpning, to referatversjoner, oppfølging, avlysning og sletting; sikkerhetskopi, endring og gjenoppretting; elbillading; utløpt sesjon i beskyttet modus; 18 sider i 375 px bredde |
| Claude Code (skript lokalt) | røyktesten av Windows-pakken; oppgradering av en database laget av forrige versjon, med uendrede data og intakt kopi i `pre-migration` |

## Ikke prøvd

Ren Windows-maskin uten .NET, annen Windows-bruker, Edge og Firefox med møtedelen, skjermleser, fullstendig tastaturbruk, to faner samtidig, SmartScreen på en annen maskin og bruk av andre enn utvikleren og prosjekteieren. Status per utgivelseskriterium står i [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md).
