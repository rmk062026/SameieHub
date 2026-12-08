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

1926 automatiske tester i ett prosjekt, `tests/SameieHub.Tests` (xUnit 2.9.3 og bUnit 2.15.2).

| Mappe | Antall | Hva som er ekte | Eksempler |
|---|---|---|---|
| `Domain/` | 721 | entiteter og tjenester, med fake repositories | `TaskItemTests`, `ChargingReconcilerTests`, `MeetingStatusRulesTests` |
| `Infrastructure/` | 378 | SQLite-filer, ekte migreringer, filsystem | `TaskItemRelationTests`, `MeetingPersistenceTests`, `DatabaseRestoreTests` |
| `Web/` | 513 | Razor-komponenter rendret uten nettleser (bUnit) | `TaskListTests`, `MeetingPagesTests`, `BackupPageTests` |
| `Startup/` | 312 | oppstart, Windows-modus og tilgangsvern, delvis mot en ekte lokal server | `AccessGuardTests`, `WindowsStartupTests`, `SessionCircuitHandlerTests` |
| `Architecture/` | 2 | prosjektreferansene | `DependencyDirectionTests` |

Antallet viser ikke hvor godt testene dekker virkelig bruk.

## Prinsipper

- **TDD for forretningslogikk:** test først, se den feile av riktig grunn, implementer, rydd.
- **Ekte SQLite i integrasjonstestene**, ikke EF InMemory, som ikke håndhever fremmednøkler. `SqliteTestDatabase` lager en egen fil per test, kjører migreringene og kan simulere omstart (`RestartAsync`) eller en eldre skjemaversjon.
- **Fakes i stedet for mock-bibliotek.** Fakes kan simulere feil, men beviser ikke SQL, transaksjoner eller fremmednøkler. Det gjør bare testene mot SQLite. Tilbakerulling testes ved at en trigger i testdatabasen får SQLite til å avbryte midt i en operasjon.
- **Styrt tid** med `ManualTimeProvider`, blant annet rundt midnatt og sommertid.
- **Navn:** `Metode_Scenario_ForventetResultat`.

## Databasevalg og oppgradering fra versjon 1

| Fil | Dekker |
|---|---|
| `Startup/DatabaseSelectionTests` | reglene for hvilken database en start får, med oppdiktede baner |
| `Startup/DatabaseStartTests` | det bygde programmet startet som egen prosess med en oppdiktet Windows-brukermappe (`USERPROFILE`), slik at «den ordinære databasen» ligger i en midlertidig mappe. Hver test kontrollerer det med `--show-database` før noe startes |
| `Infrastructure/V1UpgradeTests` | oppgradering av en database fra versjon 1 |

`Fixtures/v1.0.0-kodehode.sql` er en database laget av **koden i taggen `v1.0.0-kodehode`**: de egne migreringene, demodataene og møtetjenesten, skrevet ut som SQL-tekst. Alt innhold er oppdiktet. Filen redigeres ikke og lages ikke på nytt av nyere kode, siden den er beviset på hva versjon 1 lagret. Testene kontrollerer migreringshistorikken, at migreringene fra versjon 1 fortsatt gir nøyaktig samme skjema, at hver rad og kolonne er uendret etter oppgradering med samme klasse som Windows-versjonen bruker (`DatabaseUpgrader`), integritet og fremmednøkler, og at boenheter, saker, oppgaver, møter og elbillading leses med koblingene.

Den første nye migreringen i versjon 2 (`AddMeterReadingHistory`, M2a) kontrolleres mot den samme filen.

## Sporbare målerdata (M2a)

| Fil | Dekker |
|---|---|
| `Domain/MeterReadingPrecisionAndIdentityTests` | seks desimaler og grensene, `PublicId`, sletting og gjenoppretting på selve avlesningen |
| `Domain/MeterReadingHistoryServiceTests` | revisjoner, obligatorisk begrunnelse, logisk sletting, kronologi ved gjenoppretting |
| `Infrastructure/MeterReadingHistoryPersistenceTests` | eksakt lagring, unike ID-er, delvis indeks, fremmednøkler, feil midt i lagringen og samtidige endringer |
| `Infrastructure/MeterReadingHistoryUpgradeTests` | rader fra versjon 1 får `PublicId`, kan korrigeres og slettes, og kopien fra før oppgraderingen finnes |
| `Infrastructure/MeterReadingConcurrencyTests` | en annen endring lagt inn midt i en korreksjon, sletting, gjenoppretting eller registrering (`Fakes/InterruptingReadingRepository`), venting på en annen skriver, og parallelle kall |
| `Web/ReadingHistoryPagesTests` | inntasting og visning av desimaler, bevarte sekunder, begrunnelser, historikk, gjenoppretting og skjemaer som er blitt foreldet |

`Startup/DatabaseStartTests` kontrollerer i tillegg at en utviklingsstart oppgraderer bare sin egen database når den ordinære (i en oppdiktet brukermappe) er fra versjon 1, og `Infrastructure/DatabaseRestoreTests` at en sikkerhetskopi fra versjon 1 gjenopprettes med hver rad og kolonne uendret. `Infrastructure/V1UpgradeTests` kontrollerer i tillegg at en oppgradering som feiler halvveis, lar databasen stå som før og kan kjøres på nytt.

## Fysiske målere og målerbytte (M2b)

| Fil | Dekker |
|---|---|
| `Domain/MeterRegisterRulesTests` | bytte, serienummer, tidspunkter, annullering og koblinger med periode, uten database |
| `Domain/ReplacedMeterReadingTests` | registrering, korreksjon, sletting og gjenoppretting etter et bytte |
| `Domain/ReplacementAnnulmentTests` | hvilke avlesninger en annullering sletter: begge verdier, manglende verdi, registrering på samme tidspunkt, korrigerte og slettede bytteavlesninger |
| `Domain/ReplacedMeterReconciliationTests` | forbruk per fysisk måler (for eksempel 8450 → 0 → 125 gir riktig sum og aldri differanse på tvers), manglende verdier |
| `Infrastructure/MeterReplacementPersistenceTests` | alt eller ingenting ved databasefeil, samtidige bytter, annullering samtidig med registrering og korreksjon, regler i databasen, omstart og sikkerhetskopi |
| `Infrastructure/PhysicalMetersUpgradeTests` | oppgradering fra versjon 1 og fra en database med M2a-historikk, gjentatt start, oppgradering som feiler, bytte av en måler fra versjon 1 |
| `Web/MeterReplacementPagesTests` | skjemaet, feilmeldinger, historikk for tidligere måler, annullering, samlet avlesning og avstemming |

### Lenker, andre navn og installasjonsfiler
- `Startup/DatabaseLinkTests` lager junctions, harde lenker, brutte lenker, korte 8.3-navn og spesielle skrivemåter i en midlertidig mappe, der «den ordinære databasen» er en oppdiktet fil. Testen for korte navn krever at stasjonen med den midlertidige mappen har 8.3-navn, og feiler ellers.
- `Startup/DatabaseStartTests` starter i tillegg programmet med en utviklingsmappe som er en junction til den ordinære i en oppdiktet brukermappe.
- Symbolske lenker, `subst` og nettverksstasjoner har ingen automatisk test (symbolske lenker krever utviklermodus eller administrator). `subst` er prøvd for hånd 3. desember 2026.
- `scripts/Test-PreviewInstallerGuard.ps1` kontrollerer at en testversjon ikke installeres over versjon 1 eller en ferdig versjon.
- `Startup/InterruptedMigrationTests` venter til enkeltinstanslåsen er fri før programmet startes på nytt etter at det er drept. Rett etter avslutningen kan neste start ellers få «SameieHub kjører allerede».
- `Startup/DatabaseStartTests` leser databasen til et drept program først når `-wal`- og `-shm`-filene kan åpnes eksklusivt, fordi Windows frigjør dem litt etter at prosessen er meldt avsluttet. Feiler lesingen likevel, viser meldingen SQLites utvidede feilkode og filene i mappen.
- Oppstartstestene sletter de midlertidige mappene sine med `TestLinks.DeleteFolder`. Den fjerner junctions som lenker og prøver på nytt i omtrent fem sekunder når en fil er kortvarig i bruk; en vedvarende lås gir fortsatt feil. `Startup/TestLinksTests` kontrollerer dette.

## Avbrutt migrering

| Fil | Dekker |
|---|---|
| `Infrastructure/AbandonedMigrationLockTests` | egen etterlatt lås fjernes uten tap av rader; lås av ukjent opphav beholdes, også til en levende EF-migrering uten vernet (WAL og rollback-journal); kontrollert fjerning med sikkerhetskopi; gjentatte og samtidige starter; tidsgrensen og innstillingen; fillåsens navn; feil under migreringen; gjenoppretting av en kopi med lås |
| `Startup/InterruptedMigrationTests` | det bygde programmet drepes mens det oppgraderer en midlertidig database fra versjon 1 (med 100 000 oppdiktede avlesninger) og startes på nytt; ukjent lås og `--remove-migration-lock`; ugyldig tidsgrense; to programmer startes samtidig |
| `Startup/WindowsStartupTests` | de norske meldingene |

Testen som holder programmet fast midt i migreringen, må ta skrivelåsen i det korte rommet etter at EF Core har satt låseraden. Den venter derfor uten pause. Klarer den det ikke, feiler den tydelig i stedet for å bestå uten å ha testet avbruddet. Før databasen leses rett etter et tvangsavsluttet program, venter testene ut en forbigående I/O-feil fra SQLite.

## Møtedelen

| Fil | Dekker |
|---|---|
| `Domain/MeetingStatusRulesTests` | statusoverganger og redigeringsvern, 44 testtilfeller (prosjekteierens egne) |
| `Domain/MeetingTests`, `MeetingPartsTests` | validering av møtet og delene |
| `Domain/MeetingServiceTests` | låsing, referatversjoner, rekkefølge og oppfølging |
| `Infrastructure/MeetingPersistenceTests` | lagring, omstart, fremmednøkler og migrering uten datatap |
| `Web/MeetingPagesTests` | sidene |
| `Domain/FlexibleFacilityReconciliationTests` | avstemming med 1, 4, 8 og 12 undermålere, manglende mot 0, installasjon og uttak midt i perioden, historiske perioder (M2c) |
| `Infrastructure/FacilitySetupPersistenceTests` | migreringen `AddFacilitySetups`, overføring fra versjon 1, erklæringer i SQLite (M2c) |
| `Domain/ReadingRoundTests` | rundereglene med fakes: tom, delvis og fullført runde, 0 mot manglende, 2/5/8 undermålere, målerbytte, tilstandsoverganger, foreldet nummer, dobbeltregistrering, avbrutt runde, tilknytning og avbrudd av avlesninger som fantes fra før (M2d) |
| `Infrastructure/ReadingRoundPersistenceTests` | migreringen `AddReadingRounds`, runder i SQLite, samtidige faner, korreksjon og sletting etter fullføring, tilknytning og avbrudd (også gjentatt og samtidig), foreldet fullføring, databasens egne sperrer (M2d) |
| `Web/ReadingRoundPagesTests` | listen og rundesiden (M2d) |
| `Domain/PowerInvoiceTests` | strømfakturaer med fakes (M3a): de to fiktive eksemplene, faktura uten linjer, kreditnota og negative beløp, korreksjon, duplikat og lovlige unntak, utkast uten periode, statusoverganger, historikk, utdatert skjermbilde, avvik mellom linjer og totaler, mva som aldri beregnes, desimalpresisjon, og at kWh aldri summeres |
| `Infrastructure/PowerInvoicePersistenceTests` | fakturaer i SQLite (M3a): eksemplene etter omstart, eksakte beløp, linjer erstattet med gammel verdi i revisjonen, databasens egne sperrer, samtidige registreringer og endringer, og at målere, avlesninger og runder aldri endres |
| `Infrastructure/PowerInvoiceConcurrencyTests` | en annen endring startes mellom lesing og lagring: den må vente, avvises etter det som faktisk ble lagret, og overskriver verken data eller historikk (M3a) |
| `Infrastructure/PowerInvoicesUpgradeTests` | migreringen `AddPowerInvoices` mot en database med eksisterende data: hver rad i hver tabell uendret, bare tre nye tomme tabeller (M3a) |
| `Web/FacilitySetupPageTests` | siden Anlegg og avstemmingsvisningen, merking av ikke kontrollert antall, 0 kWh mot manglende, 2/5/8 undermålere (M2c) |

## GitHub Actions

`.github/workflows/ci.yml` kjører ved push til `main` og på pull requests, på en Windows-maskin hos GitHub.

| Jobb | Kontrollerer |
|---|---|
| `build-and-test` | bygg og alle testene i Release |
| `windows-package` | publiserer programmet og kjører `Test-WindowsPackage.ps1` (93 kontroller) |
| `windows-installer` | bygger installasjonsfiler og kjører `Test-PreviewInstallerGuard.ps1` (36 kontroller), `Test-Installer.ps1` (63 kontroller) og `Test-InterruptedUpdate.ps1` (15 kontroller) |

Windows-skriptene er beskrevet i [DEVELOPMENT.md](DEVELOPMENT.md). `Test-Installer.ps1` installerer og avinstallerer på ekte og nekter å kjøre hvis SameieHub allerede er installert.

## Manuelt prøvd

| Hvem | Hva |
|---|---|
| Prosjekteieren | sikkerhetskopi og gjenoppretting i en vanlig nettleser (virket); oppstart av demoen; opprettet møte og agendapunkter, endret en agendatittel og flyttet punkter |
| Claude Code (styrt nettleser, midlertidige databaser med fiktive data) | møteflyten med godkjenning, låsing, gjenåpning, to referatversjoner, oppfølging, avlysning og sletting; sikkerhetskopi, endring og gjenoppretting; elbillading; utløpt sesjon i beskyttet modus; 18 sider i 375 px bredde |
| Claude Code (skript lokalt) | røyktesten av Windows-pakken; oppgradering av en database laget av forrige versjon, med uendrede data og intakt kopi i `pre-migration` |

## Ikke prøvd

Ren Windows-maskin uten .NET, annen Windows-bruker, Edge og Firefox med møtedelen, skjermleser, fullstendig tastaturbruk, to faner samtidig, SmartScreen på en annen maskin og bruk av andre enn utvikleren og prosjekteieren. Status per utgivelseskriterium står i [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md).
