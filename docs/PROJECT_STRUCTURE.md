# Prosjektstruktur

Denne filen forklarer hva som ligger hvor i SameieHub, og hvorfor. For hvordan delene samarbeider, se [ARCHITECTURE_EXPLAINED.md](ARCHITECTURE_EXPLAINED.md). For kode, se [CODE_WALKTHROUGH.md](CODE_WALKTHROUGH.md).

Oversikten gjelder `main` per 2. desember 2026.

## Oversikt

```
SameieHub/
├── SameieHub.slnx                  løsningsfilen (de fire prosjektene)
├── README.md                       hovedinngangen
├── CLAUDE.md                       arbeidsregler for AI-agenten (Claude Code)
├── .editorconfig                   kodestil
├── .gitattributes / .gitignore     linjeskift og hva git ignorerer
├── dotnet-tools.json               låser verktøyet dotnet-ef til 10.0.15
├── .github/workflows/              ci.yml og release-build.yml
├── docs/                           dokumentasjon (indeks i docs/README.md)
├── scripts/                        demo, publisering, installasjonsfil og pakketester
├── installer/SameieHub.iss         Inno Setup-oppsettet
├── packaging/windows/              filer som følger med zip-pakken
├── src/
│   ├── SameieHub.Domain/           forretningsregler, uten EF/Blazor
│   ├── SameieHub.Infrastructure/   EF Core, SQLite, sikkerhetskopi, demodata
│   └── SameieHub.Web/              Blazor-appen: sider, oppstart, Windows-modus
└── tests/SameieHub.Tests/          xUnit- og bUnit-tester
```

Testkoden er større enn produksjonskoden.

## Hvorfor fire prosjekter?

```mermaid
graph LR
    Web["SameieHub.Web<br/>(UI, oppstart)"] --> Infrastructure["SameieHub.Infrastructure<br/>(EF Core, SQLite)"]
    Web --> Domain["SameieHub.Domain<br/>(regler)"]
    Infrastructure --> Domain
    Tests["SameieHub.Tests"] --> Web
    Tests --> Infrastructure
    Tests --> Domain
```

Pilene er `ProjectReference` i `.csproj`-filene. Retningen er viktig: **Domain kjenner ingen av de andre**. Det gir tre konkrete gevinster:

1. **Reglene kan testes uten database og uten nettleser.** `TaskItemTests` oppretter en `TaskItem` i minnet og sjekker reglene direkte.
2. **Teknologi kan byttes uten å røre reglene.** Domain har ingen pakkeavhengigheter (se `SameieHub.Domain.csproj`: bare `net10.0`, `Nullable` og `ImplicitUsings`). Infrastructure har EF Core-pakkene, Web har Blazor.
3. **Retningen vokses ikke skjev.** Testen `Architecture/DependencyDirectionTests.cs` feiler hvis Domain begynner å referere EF Core, SQLite, ASP.NET, Infrastructure eller Web, eller hvis Infrastructure refererer Web.

Ulempen er flere filer og litt mer «pynt» (grensesnitt, mapping mellom lagene) enn om alt lå i ett prosjekt. For et så lite program kunne ett prosjekt fungert. Se [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md) for avveiningen.

## Rotfiler

| Fil | Hva den gjør / hvorfor | Hva skjer ved endring |
|---|---|---|
| `SameieHub.slnx` | Ny, XML-basert løsningsfil som lister de fire prosjektene. Brukes av `dotnet build/test SameieHub.slnx` og av CI. | Et prosjekt som ikke står her, bygges og testes ikke av CI. |
| `CLAUDE.md` | Prosjektregler for AI-agenten: mål, avgrensninger, kodekonvensjoner, test- og git-regler, milepælsarbeid. Les av Claude Code ved hver økt. | Endrer hvordan agenten jobber, ikke hvordan appen virker. |
| `README.md` | Hovedinngangen: hva programmet er, oppstart, bruk, begrensninger og lenker. | Ingen effekt på bygg. |
| `.editorconfig` | Kodestil: UTF-8, 4 mellomrom, file-scoped namespaces (`warning`), `using` utenfor namespace, `var`-regler, klammer. | Stilbrudd vises som advarsler i editor/bygg. |
| `Directory.Build.props` | Versjonen som utvikles (`2.0.0-alpha.0` når byggingen ikke får en annen). | Alle prosjektene |
| `.gitattributes` | `* text=auto`: normaliserer linjeskift. Gir «LF will be replaced by CRLF»-meldinger på Windows. | Påvirker bare linjeskift i git. |
| `.gitignore` | Standard Visual Studio-liste pluss regler som holder databasefiler, hemmeligheter og backuper utenfor git. | Feil her kan gjøre at databasefiler havner i repoet. |
| `dotnet-tools.json` | Lokalt verktøymanifest: `dotnet-ef` 10.0.15 (`rollForward: false`). `dotnet tool restore` henter det. | Annen versjon kan gi migreringer som ikke passer EF Core 10.0.15. |
| `.github/workflows/` | Se under. | Kan stoppe eller endre kvalitetskontrollen. |
| `scripts/` | Se under. | Påvirker demo og pakking, ikke selve programmet. |

### `.github/workflows/`
`ci.yml` kjører ved push til `main` og på pull requests, på `windows-latest`, med tre jobber: `build-and-test` (restore, bygg og alle tester i Release), `windows-package` (publiserer programmet og røyktester det) og `windows-installer` (kontrollerer vernet mot testversjoner, bygger installasjonsfilen og tester installasjon, oppdatering, avbrutt oppdatering og avinstallasjon). `release-build.yml` startes for hånd eller av en versjonstag, bygger utgivelsesfiler og publiserer ingenting.

### `scripts/`
| Skript | Hva |
|---|---|
| `demo.ps1`, `Start-demo.cmd`, `Nullstill-demo.cmd` | demoen: `create`, `start`, `launch`, `reset`, `info`. Se [DEMO.md](DEMO.md). |
| `Publish-Windows.ps1`, `Build-Installer.ps1`, `Build-Release.ps1`, `Get-Version.ps1` | zip-pakke, installasjonsfil og utgivelsesfiler |
| `Test-WindowsPackage.ps1`, `Test-Installer.ps1`, `Test-InterruptedUpdate.ps1`, `Test-PreviewInstallerGuard.ps1`, `Send-ConsoleSignal.ps1` | kontroller av Windows-versjonen |

## `src/SameieHub.Domain`

Ren C#. **Ingen** EF Core, SQLite eller Blazor. Her ligger alt som er «sant» om sameiet, uavhengig av hvordan det lagres og vises.

Mønsteret går igjen per område (boenhet, styresak, oppgave, elbillading, møte): en **entitet** med regler, en **Details-record** for redigerbare verdier, **enums**, et **repository-grensesnitt**, en **tjeneste** og ofte rene **filter/sorterings**-klasser.

### Boenheter
| Fil | Innhold |
|---|---|
| `HousingUnit.cs` | Entiteten. Validerer adresse, seksjonsnummer, areal, to eiere (navn/telefon/e-post), merknader. `private set` på alle egenskaper, `UpdateDetails` validerer alt først, `Deactivate`/`Activate`. |
| `HousingUnitDetails.cs` | `record` med alle redigerbare felt. Brukes av skjema og tjeneste. |
| `HousingType.cs` | `enum`: Duplex, DetachedHouse, TerracedHouse, Apartment, Other. |
| `HousingUnitService.cs` | Bruksscenarier: registrer, hent, endre, (de)aktiver, slett. Snakker bare mot `IHousingUnitRepository`. |
| `IHousingUnitRepository.cs` | Kontrakt for lagring. Implementeres i Infrastructure (EF) og i tester (fake). |
| `HousingUnitFilter.cs`, `HousingUnitStatusFilter.cs` | Ren søke/filterlogikk (adresse, begge eiernavn, aktiv/inaktiv). |
| `HousingUnitInUseException.cs` | Kastes når en boenhet ikke kan slettes fordi andre poster peker på den. |

### Styresaker
`BoardCase.cs` (entitet med status, prioritet, møtedato, vedtak og vedtaksdato, `UpdatedAt`), `BoardCaseDetails.cs`, `BoardCaseStatus.cs` (New, InProgress, Decided, Closed), `BoardCasePriority.cs`, `BoardCaseService.cs` (regler for kobling til aktiv boenhet, status og vedtak), `IBoardCaseRepository.cs`, `BoardCaseFilter.cs`, `BoardCaseSorting.cs`, `BoardCaseInUseException.cs`.

### Oppgaver
`TaskItem.cs` (entitet: status, `CompletedAt`, `IsOverdue`, to valgfrie koblinger), `TaskItemDetails.cs`, `TaskItemStatus.cs`, `TaskItemCategory.cs` (General, Maintenance), `TaskItemPriority.cs`, `TaskItemService.cs`, `ITaskItemRepository.cs`, `TaskItemFilter.cs`, `TaskItemSorting.cs`.

### Møter
| Fil | Innhold |
|---|---|
| `Meeting.cs`, `MeetingDetails.cs`, `MeetingType.cs`, `MeetingStatus.cs` | møtet og statusene (`Planned`, `Held`, `Approved`, `Cancelled`) |
| `MeetingStatusRules.cs` | lovlige statusoverganger og redigeringsvern (prosjekteierens egen kode) |
| `AgendaItem*.cs`, `MeetingAttendee*.cs`, `AttendanceStatus.cs`, `MeetingDecision*.cs`, `DecisionResult.cs`, `DecisionFollowUp.cs` | agenda, deltakere, forslag og vedtak, oppfølging |
| `MeetingMinutesVersion.cs`, `MeetingSnapshot.cs`, `MeetingContent.cs` | bevarte referatversjoner og samlet innhold |
| `MeetingService.cs`, `IMeetingRepository.cs` | bruksscenariene og lagringskontrakten |

### Felles
| Fil | Innhold |
|---|---|
| `NorwegianTime.cs` | Konverterer UTC til norsk tid og finner «dagens norske dato» (`Europe/Oslo`, med Windows-navnet som reserve). Brukes av oppgavetjenesten og av UI. |
| `DashboardOverview.cs` | Ren beregning av dashboard-tall og lister (`DashboardOverview.Create(...)`). Ingen avhengigheter. |
| `TextRules.cs` | `internal` hjelpeklasse for tekstvalidering som deles av elbilladeklassene. |

### Elbillading (domene, M4E-A)
| Fil | Innhold |
|---|---|
| `ChargingFacility.cs` | Det ene ladeanlegget. |
| `EvCharger.cs`, `EvChargerDetails.cs`, `ChargerStatus.cs` | Laderen til en boenhet, og administrativ status (InUse, NotInUse, TemporarilyDisabled). |
| `Meter.cs` | `Meter` med `MeterKind` (Main/Sub) og `CabinetNumber` 1 eller 2 for undermålere. |
| `MeterReading.cs`, `MeterReadingDetails.cs` | En avlesning (UTC-tidspunkt, kWh med inntil tre desimaler). |
| `MeterHistory.cs` | Felles regler og beregninger for alle målere: sortering, forbruk mellom avlesninger, nærmeste avlesning, kronologikontroll. |
| `ChargingReconciliation.cs` | Avstemming: hovedmåler mot summen av undermålere, uten å estimere manglende data. |
| `ChargingReadingSet.cs` | Records for samlet registrering av hovedmåler og undermålere. |
| `ChargingService.cs` | Oppsett, registrering, korrigering og avstemming. |
| `ChargingRepositories.cs` | Fire grensesnitt (anlegg, lader, måler, avlesning). Implementert i `Infrastructure/Persistence/EfChargingRepositories.cs` (M4E-B). |
| `ChargingExceptions.cs` | `EvChargerAlreadyExistsException`, `ChargingFacilityAlreadyExistsException`, `MeterReadingSequenceException`. |

## `src/SameieHub.Infrastructure`

Kobler Domain til en ekte database. Avhenger av Domain og av pakkene `Microsoft.EntityFrameworkCore.Sqlite` og `Microsoft.EntityFrameworkCore.Design` (10.0.15, pinnet fordi EF Core 11 ikke passer med `net10.0`).

| Fil | Hva den gjør | Brukes av |
|---|---|---|
| `ServiceCollectionExtensions.cs` | `AddSameieHubInfrastructure(path)`: oppretter mappen, registrerer `IDbContextFactory` med `Data Source=...;Foreign Keys=True`, repositoryene og tjenestene for sikkerhetskopi, gjenoppretting og oppgradering. `MigrateSameieHubDatabaseAsync()` kjører `Database.MigrateAsync()`. | `WebAppSetup`, `Program.cs`, `SqliteTestDatabase` |
| `Persistence/SameieHubDbContext.cs` | EF Core-kartet: tabellene, enum som tekst, UTC-konvertering og fremmednøkler (`Restrict`, med ett unntak for koblingsraden til oppfølgingsoppgaver). Endring her krever ny migrering. | Alle EF-repositories |
| `Persistence/EfHousingUnitRepository.cs`, `EfBoardCaseRepository.cs`, `EfTaskItemRepository.cs`, `EfMeetingRepository.cs` | Implementerer repository-grensesnittene med en kortlivet `DbContext` per operasjon. Fremmednøkkelbrudd ved sletting oversettes til `…InUseException`. | Tjenestene i Domain (via DI) |
| `Persistence/DatabaseUpgrader.cs` | Windows-modus: kontrollerer databaseversjonen, tar kopi før migrering og migrerer. | `Program.cs` |
| `Persistence/SqliteConstraintErrors.cs` | Kjenner igjen et fremmednøkkelbrudd i SQLite på feilkoden (19 med 787, eller 1811 når meldingen også nevner FOREIGN KEY). | Repositoryene |
| `Persistence/EfChargingRepositories.cs` | De fire elbilladerepositoryene (`EfChargingFacilityRepository`, `EfEvChargerRepository`, `EfMeterRepository`, `EfMeterReadingRepository`). Operasjoner som lagrer flere rader sammen bruker en eksplisitt databasetransaksjon. | Elbilladetjenesten via DI |
| `Persistence/DatabaseLocation.cs` | De faste stedene for den ordinære databasen og utviklingsdatabasen. | `Web/Hosting/DatabaseSelection.cs` |
| `Persistence/DesignTimeDbContextFactory.cs` | Brukes bare av `dotnet ef` når migreringer lages (`design-time.db`, åpnes aldri for ekte data). | Verktøyet `dotnet ef` |
| `Demo/DemoDatabaseSeeder.cs` | Oppretter det fiktive Fiktivdalen Sameie, inkludert ladeanlegget, via de ekte tjenestene, og avgjør om en database er tom, komplett, eldre, delvis eller annet (`InspectAsync`). Inneholder også `DemoDatabaseLocation`, tilstanden og unntakene. | `Program.cs` (bare med `--seed-demo` og `--check-demo`), tester |
| `Backup/IDatabaseBackup.cs`, `SqliteDatabaseBackup.cs`, `DatabaseBackupValidator.cs` | Sikkerhetskopiering (M5A): kontrakten, motoren som bruker SQLites innebygde backup, og kontrollene en backup må bestå. Gjenoppretting kom i M5B. | `AddSameieHubInfrastructure` (DI), tester |
| `Backup/BackupTransfer.cs`, `BackupContentSummary.cs` | Midlertidig håndtering for brukergrensesnittet (M5C): nedlasting uten offentlig adresse, opplasting under fast navn med størrelsesgrense og sletting, og antall i en backup. | `AddSameieHubInfrastructure` (DI), `BackupPage` |
| `Restore/IDatabaseRestore.cs`, `SqliteDatabaseRestore.cs`, `BackupFileInspector.cs` | Gjenoppretting (M5B): kontrakt og utfall, motoren (klargjøring, bytte ved oppstart, journal og recovery) og klassifisering av sikkerhetskopier. Skjermen kom i M5C. | `AddSameieHubInfrastructure` (DI), `Program.cs` (ett kall ved oppstart), tester |
| `Demo/DemoChargingPlan.cs` | Det faste ladeinnholdet i demoen (ladere, skap, status, målerstander, rundenes tidspunkt). Brukes både til å opprette og til å kontrollere. | `DemoDatabaseSeeder` |

### Migreringene (`Persistence/Migrations/`)
Genererte filer (`dotnet ef migrations add`). Hver migrering har en `Up` (gjør endringen) og en `Down`, og en `.Designer.cs`-fil med et øyeblikksbilde av modellen den gangen. `SameieHubDbContextModelSnapshot.cs` er det nyeste bildet av hele modellen; EF sammenligner modellen med det for å lage neste migrering.

| Migrering | Hva |
|---|---|
| `20261117121842_InitialCreate` | Tabellen `HousingUnits` med bare `Id` og `Address`. |
| `20261117130611_AddHousingUnitDetails` | Flere kolonner på `HousingUnits`: bolignummer, seksjonsnummer, boligtype, areal, eier 1 og eier 2 (navn, telefon, e-post), merknader og `IsActive`. |
| `20261118120607_AddBoardCases` | `BoardCases` med fremmednøkkel til `HousingUnits` (Restrict). |
| `20261118130406_AddBoardCaseDecisionDate` | Vedtaksdato. |
| `20261119083132_AddTaskItems` | `TaskItems` med to valgfrie fremmednøkler (Restrict) og to indekser. |
| `20261120091703_AddChargingFacility` | `ChargingFacilities`, `EvChargers`, `Meters` og `MeterReadings` med fremmednøkler (Restrict), unike indekser og `CHECK`-regler. |
| `20261201111216_AddMeetings` | De seks møtetabellene. Ingen eksisterende tabell endres. |

**Ikke endre en migrering som allerede er brukt.** En database som har kjørt den vil ikke kjøre den på nytt, og skjemaene vil da divergere. Endringer gjøres med en ny migrering. Fordi filene er genererte, leses de, men redigeres ikke for hånd (unntaket var en bevisst standardverdi for `IsActive`, gjort før migreringen ble brukt).

## `src/SameieHub.Web`

Blazor Web App med Interactive Server. Avhenger av Domain og Infrastructure.

| Fil / mappe | Innhold |
|---|---|
| `Program.cs` | Appens inngang: velger databasesti, håndterer demokommandoene og Windows-modus, gjennomfører ventende gjenoppretting og migrerer. |
| `Hosting/DatabaseSelection.cs` | Avgjør hvilken database en start får, og nekter utvikling og testversjoner den ordinære. | `Program.cs`, `WindowsHost` |
| `Hosting/RealFilePath.cs` | Spør Windows hvor en bane egentlig fører (lenker, korte navn), uten å åpne innholdet. | `DatabaseSelection.cs` |
| `appsettings.json`, `appsettings.Development.json` | Loggnivåer og `AllowedHosts`. Databasesti settes ikke her, men med `Database:Path`/`Database__Path`. |
| `Properties/launchSettings.json` | Visual Studio/`dotnet run`-profiler: `http://localhost:5254` og `https://localhost:7113`. |
| `Components/App.razor` | HTML-skallet: stiler, `Routes`, Blazor-skriptet. Slår av prerendering (`InteractiveServerRenderMode(prerender: false)`). |
| `Components/Routes.razor` | Ruteren: finner siden som matcher URL-en. |
| `Components/_Imports.razor` | Felles `@using` for alle komponenter. |
| `Components/Layout/` | `MainLayout`, `NavMenu` (Oversikt, Styresaker, Møter, Oppgaver, Boenheter, Elbillading, Sikkerhetskopi, Om), `ReconnectModal`, `ShutdownControl` og `ShutdownNotice`. |
| `Components/Shared/` | Felles byggeklosser (`PageHeader`, `DetailItem`, `Disclosure`, `MoreMenu`, `QuickTabs` m.fl.) og `NorwegianDateFormat`. `ComingSoon` brukes ikke lenger. |
| `Components/Pages/Dashboard.razor`, `Om.razor` | Forsiden (`/`) og «Om SameieHub» (`/om`). |
| `Components/Pages/Meetings/` | Møter (`/moter...`): liste, skjema, detaljside med agenda, deltakere, vedtak og referatversjoner. |
| `Hosting/` | Oppstart og Windows-modus: `WebAppSetup` (DI og pipeline), `WindowsHost`, `WindowsStartup`, `InstanceLock`, tilgangsvern (`AccessSession`, `AccessGuardMiddleware`, `SessionCircuitHandler`) og avslutning/omstart. |
| `Components/Pages/HousingUnits/` | Liste, opprett, rediger, detalj, felles skjema (`HousingUnitForm`), `HousingUnitFormModel`, `HousingUnitFieldMessages` (norske feilmeldinger per felt), merker og tekster. |
| `Components/Pages/BoardCases/` | Tilsvarende for styresaker (`/styresaker...`). |
| `Components/Pages/TaskItems/` | Tilsvarende for oppgaver (`/oppgaver...`) og `TaskDueDate` (forfalt/frist i dag). |
| `Components/Pages/Settings/` | Sikkerhetskopi (`/innstillinger/sikkerhetskopi`): `BackupPage` (lag og last ned, velg og kontroller fil, bekreft, omstart), `BackupPage.razor.js` (leverer filen til nettleseren) og `RestoreResultNotice` (resultatet etter omstart, også på forsiden). |
| `Components/Pages/Charging/` | Elbillading (`/elbillading...`): oversikt, ladere (opprett, rediger, detalj), samlet avlesning, avstemming, målerhistorikk, og små seksjoner for boenhetssiden og dashboardet. |
| `Components/Pages/Error.razor`, `NotFound.razor` | Feil- og ikke-funnet-sider. |
| `wwwroot/app.css`, `favicon.png` | Egen CSS (mørk meny, lys flate, blå aksent) og ikon. `wwwroot/lib/` er Bootstrap (ikke gjennomgått fil for fil; tredjepartskode). |

Hver modul har samme form: **List** → **Create/Edit** (begge bruker **Form**) → **Detail**. Skjema bruker en `…FormModel` (feltene i skjemaet) og `…ToDetails()` før de går til tjenesten.

## `tests/SameieHub.Tests`

Ett testprosjekt med xUnit (`Fact`/`Theory`) og bUnit for Razor-komponenter. Mappene speiler lagene; se også [TESTING.md](TESTING.md).

| Mappe | Hva testes | Eksempler |
|---|---|---|
| `Domain/` | Regler og tjenester i minnet, med fake repositories. | `HousingUnitTests`, `TaskItemServiceTests`, `ChargingReconcilerTests`, `DashboardOverviewTests` |
| `Infrastructure/` | Ekte SQLite-fil, ekte migreringer: lagring, omstart, fremmednøkler, migrering fra gammelt skjema, demo-seeding. | `TaskItemRelationTests`, `TaskItemMigrationTests`, `DemoDatabaseSeederTests` |
| `Web/` | Razor-sider med bUnit og fake repositories. | `TaskListTests`, `DashboardTests`, `UiTestBase` (felles oppsett) |
| `Architecture/` | At avhengighetsretningen holdes. | `DependencyDirectionTests` |
| `Startup/` | Windows-oppstart, tilgangsvern, avslutning og omstart. | `AccessGuardTests`, `WindowsStartupTests` |
| `Fakes/` | Testdobler, blant annet fake repositories, `ManualTimeProvider` (klokke testen styrer) og `CapturingLoggerProvider`. | |

`Infrastructure/SqliteTestDatabase.cs` er det viktigste hjelpeverktøyet: lager en temp-fil, kjører de ekte migreringene, og kan «restarte» applikasjonen mot samme fil (`RestartAsync`) eller migrere til en bestemt eldre migrering for oppgraderingstester.

## Hva er generert, og hva er skrevet for hånd?

| Gruppe | Forklaring |
|---|---|
| Genererte | `Persistence/Migrations/*` (EF-verktøyet), `obj/` og `bin/` (ignorert av git), `wwwroot/lib/bootstrap/*` (tredjepart). |
| Skrevet som kildekode | Alt annet i `src/`, `tests/` og `docs/`. Claude Code har skrevet det meste; `MeetingStatusRules.cs` og testene for den er prosjekteierens, med veiledning fra ChatGPT. |

Se [MY_CONTRIBUTIONS.md](MY_CONTRIBUTIONS.md) for hvem som har gjort hva i arbeidsflyten.

## Avhengigheter mellom viktige filer (kort)

- `Program.cs` → `WebAppSetup.AddServices` → `ServiceCollectionExtensions.AddSameieHubInfrastructure` → `SameieHubDbContext` + `Ef…Repository`.
- Razor-sidene `@inject` tjenestene (`HousingUnitService` osv.). Tjenestene får `I…Repository` i konstruktøren. DI-containeren gir dem `Ef…Repository`.
- `Ef…Repository` bruker `IDbContextFactory<SameieHubDbContext>` og `SqliteConstraintErrors`.
- Endres en entitet i Domain (nytt felt som lagres), må `SameieHubDbContext` kontrolleres og en **ny migrering** lages, ellers feiler testene med «pending model changes».
- Endres tilkoblingsstrengen (`Foreign Keys=True`) vil fremmednøkler ikke lenger håndheves av SQLite.
