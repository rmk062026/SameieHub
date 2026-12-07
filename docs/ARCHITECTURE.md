# Arkitektur

> **Beslutningslogg.** Avsnittene er skrevet milepæl for milepæl og beskriver valgene slik de ble tatt da. Merknader viser hva som kom senere. En samlet og oppdatert forklaring står i [ARCHITECTURE_EXPLAINED.md](ARCHITECTURE_EXPLAINED.md).

## Prosjekter og avhengigheter

```mermaid
graph TD
    Web["SameieHub.Web<br/>Blazor, DI, oppstart"] --> Infra["SameieHub.Infrastructure<br/>EF Core, SQLite, repositories"]
    Web --> Domain
    Infra --> Domain["SameieHub.Domain<br/>entiteter, regler, interfaces"]
    Tests["SameieHub.Tests<br/>xUnit"] --> Web
    Tests --> Infra
    Tests --> Domain
```

| Prosjekt | Ansvar | Refererer |
|---|---|---|
| Domain | Entiteter, enums, repository-interfaces, forretningsregler. Ingen EF/SQLite/Blazor. | – |
| Infrastructure | `DbContext`, repository-implementasjoner, konfigurasjon, migreringer. | Domain |
| Web | Blazor-komponenter, navigasjon, DI og oppstart. | Domain, Infrastructure |
| Tests | Enhetstester (fake repositories), integrasjonstester mot SQLite. | alle |

Hvorfor Web refererer Infrastructure: composition root (`Program.cs`) registrerer konkrete implementasjoner i DI. Komponenter bør likevel bruke Domain-interfaces. Reglene «Domain avhenger ikke av noe» og «Infrastructure avhenger ikke av Web» sikres av `DependencyDirectionTests`.

## Beslutninger
| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Blazor Interactive Server | WebAssembly, MAUI/WPF | Én lokal prosess, ingen API, enklest å pakke. |
| SQLite + EF Core | JSON-filer, SQL Server | Én fil å sikkerhetskopiere, ingen server, relasjoner og migreringer. |
| EF Core 10.0.x | EF Core 11 | Pakkene må matche `net10.0` (11 krever net11). |
| 4 prosjekter | Ett prosjekt / flere lag | Nok separasjon til å teste regler uten UI/DB, uten overarkitektur. |
| Repository kun ved konkret nytte | Repository for alt | `DbContext` er allerede en unit of work; interfaces lages når fakes gir testverdi. |

## Datamodell (tidlig utkast fra M0)

```mermaid
erDiagram
    HousingUnit |o--o{ TaskItem : "gjelder (valgfri)"
    HousingUnit |o--o{ BoardCase : "gjelder (valgfri)"
    BoardCase |o--o{ TaskItem : "kan gi (valgfri)"
    HousingUnit {
        int Id
        string Address
        string UnitNumber
        int SectionNumber
        string HousingType
        decimal AreaSquareMeters
        string OwnerName
        string SecondOwnerName
        bool IsActive
    }
    BoardCase {
        int Id
        string Title
        string Status
        string Priority
        datetime CreatedAt
        date MeetingDate
        string Decision
        date DecisionDate
        int HousingUnitId
    }
    TaskItem {
        int Id
        string Title
        string Category
        string Status
        string Priority
        date DueDate
        string AssignedTo
        int HousingUnitId
        int BoardCaseId
        datetime CompletedAt
    }
```

Dette var utkastet før M1–M3, med bare de første tre entitetene. De endelige feltene står i avsnittene under. Databasen har i dag også tabeller for elbillading og møter, se [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md).

## Domenemodell: HousingUnit (M1A–M1E)

`HousingUnit` har `Id`, `Address`, `UnitNumber`, `SectionNumber`, `HousingType`, `AreaSquareMeters`, eier 1 (`OwnerName`, `OwnerPhoneNumber`, `OwnerEmail`), eier 2 (`SecondOwnerName`, `SecondOwnerPhoneNumber`, `SecondOwnerEmail`), `Notes` og `IsActive`. Alle properties har `private set`.

- **Opprettelse:** `new HousingUnit(address)` (bare adresse) eller `new HousingUnit(details)`.
- **Endring:** `UpdateDetails(HousingUnitDetails)` erstatter alle opplysningene. Alt valideres og normaliseres først, og først deretter tilordnes verdiene, så ugyldig input etterlater aldri objektet halvt oppdatert. `ChangeAddress()` finnes fortsatt.
- **Normalisering:** tekst trimmes; tomme valgfrie tekster blir `null`.
- **Feil:** `ArgumentException` (eller `ArgumentOutOfRangeException`) der `ParamName` er navnet på feltet. Meldingene inneholder aldri selve verdien (personvern).
- **Status:** `Deactivate()` og `Activate()` er idempotente. Inaktive enheter kan fortsatt redigeres. Data beholdes.
- **`Id`:** satt av databasen (se «Lagring» og `AssignId`).
- Reglenes grenser er offentlige konstanter (`HousingUnit.MaxAddressLength` osv.) slik at UI kan bruke de samme tallene.
- **Søk/filter:** `HousingUnitFilter.Apply(units, text, statusFilter)` er ren domenelogikk uten database. Teksten søkes (uten hensyn til store/små bokstaver) i adresse, bolignummer, seksjonsnummer og begge eiernavn. Søk gjøres i minnet fordi antallet boenheter er lite.

### Beslutninger (M1E)
| Beslutning | Alternativer | Begrunnelse |
|---|---|---|
| Seksjonsnummer er `int?` (1–9999) | tekst | Seksjonsnummer er et heltall; heltall gir enkel validering og sortering. Bolignummer med bokstaver (H0101) er eget tekstfelt. |
| `HousingType` er en enum lagret som tekst (`HasConversion<string>`) | enum som tall, fritekst | Lesbar database, tåler omrekkefølge av enum-verdier. Norske navn finnes bare i UI (`HousingTypeText`). |
| Areal er `decimal?` | `double` | Nøyaktig for m². SQLite lagrer det som TEXT; vi sorterer eller summerer ikke på det i databasen. |
| To flate sett med eierfelter | eget `Owner`-objekt/tabell (EF `OwnsOne`, relasjon) | Enklest for maks to eiere. Ingen eierskapsmodell. Feltene heter `Owner…` og `SecondOwner…` (ikke `PhoneNumber`/`Email`) for å gjøre de to settene symmetriske. |
| `HousingUnitDetails` (record) + `UpdateDetails` | stor konstruktør, mange `SetX`-metoder | Én endringsoperasjon med alt-eller-ingenting-validering uten konstruktør med 12 parametere. |
| Feil fra domenet vises ved riktig felt via `ParamName` | duplisere reglene i UI med DataAnnotations | Domenet er eneste kilde til reglene. UI har bare norske meldinger per felt (`HousingUnitFieldMessages`) og `[Required]` på adresse. |
| Ingen lengdegrenser i databasen | `HasMaxLength` | Som i M1C: SQLite håndhever ikke lengde, og grensene håndheves i domenet. |
| `IsActive` med migreringsstandard `true` | `false`/modellstandard | Eksisterende boenheter skal forbli aktive. Standarden er satt i migreringen, ikke i modellen (`HasDefaultValue(true)` ville gjort at EF overstyrte `false`). |

## Domenemodell: BoardCase (M2A)

`BoardCase` er en styresak. Domeneklassen (M2A), repository-kontrakt og tjeneste (M2B) og lagring i SQLite (M2C) finnes; UI kom i M2D.

| Felt | Type | Regel |
|---|---|---|
| `Id` | `int` | Satt av lagringen via `AssignId` (som `HousingUnit`) |
| `Title` | `string` | Obligatorisk, trimmes, maks 200 tegn |
| `Description` | `string?` | Valgfri, maks 4000 tegn |
| `Status` | `BoardCaseStatus` | `New` ved opprettelse |
| `Priority` | `BoardCasePriority` | `Normal` som standard |
| `CreatedAt` | `DateTime` | UTC, satt ved opprettelse, endres aldri |
| `UpdatedAt` | `DateTime` | UTC. Lik `CreatedAt` til saken endres. Settes bare ved en reell endring (M2B) |
| `MeetingDate` | `DateOnly?` | Valgfri kalenderdato mellom 2000-01-01 og 2100-12-31 |
| `Decision` | `string?` | Valgfri, maks 4000 tegn |
| `DecisionDate` | `DateOnly?` | Valgfri. Når styret fattet vedtaket (M2E). Bare mulig sammen med et vedtak |
| `HousingUnitId` | `int?` | Valgfri; `null` betyr hele sameiet; ellers positiv Id |
| `Notes` | `string?` | Valgfri, maks 2000 tegn |

Alle felt har `private set`. Valgfri tekst trimmes, og tom tekst blir `null`. Feil gir `ArgumentException` der `ParamName` er feltnavnet (samme mønster som `HousingUnit`, slik at UI senere kan vise melding ved riktig felt).

**Metoder:** `new BoardCase(details, createdAt)`, `UpdateDetails(details, now)`, `ChangeStatus(status, now)`, `RegisterDecision(text, decisionDate, now)`, `ClearDecision(now)`, `ToDetails()` og `AssignId(id)`. Parameteren `now` er tidspunktet for endringen (må være UTC); den brukes bare til `UpdatedAt` (se M2B).
`UpdateDetails` tar en `BoardCaseDetails`-record (tittel, beskrivelse, prioritet, møtedato, boenhet og merknader) og er alt-eller-ingenting: alt valideres først. Den dekker dermed «endre tittel og beskrivelse», «endre prioritet», «endre møtedato» og «knytte til eller fjerne kobling til boenhet» (`HousingUnitId = null` fjerner koblingen). Status og vedtak har egne metoder fordi de har regler.

### Statusendringer

```mermaid
stateDiagram-v2
    [*] --> New
    New --> InProgress
    InProgress --> Decided : krever vedtak
    New --> Decided : krever vedtak
    Decided --> Closed
    Decided --> InProgress : korrigering
    Closed --> InProgress : gjenåpning
    InProgress --> Closed
```

Diagrammet viser den vanlige veien. Reglene er bevisst enkle:
- Alle statuser kan endres til alle andre, slik at registreringsfeil kan rettes (inkludert å gjenåpne en avsluttet sak).
- **Eneste regel:** en sak kan bare settes til `Decided` når den har et vedtak.
- En sak kan være vedtatt uten å være avsluttet. `RegisterDecision` endrer ikke status; det gjør `ChangeStatus`.
- `ClearDecision` (for et vedtak registrert ved en feil) er ikke tillatt mens saken er `Decided`; endre status først. Da får en vedtatt sak aldri mangle vedtak.
- Statusendringer logges ikke foreløpig (se «Ikke implementert» under M2C).

### Beslutninger (M2A)
| Beslutning | Alternativer | Begrunnelse |
|---|---|---|
| Enum-verdier starter på 1 | starter på 0 | `default` (0) blir en ugyldig verdi som fanges, i stedet for å bli «Low»/«New» ved en feil. |
| `DateTime` i UTC for `CreatedAt`, `DateOnly` for møtedato | `DateTimeOffset`; `DateTime` for begge | Tidsstempler er UTC, kalenderdatoer har ikke klokkeslett og kan ikke få tidssoneproblemer. |
| Tidspunktet sendes inn i konstruktøren | `DateTime.UtcNow` inni klassen | Gjør klassen testbar. Tjenesten (M2B) leverer tiden via `TimeProvider`. |
| Én `UpdateDetails` + egne metoder for status og vedtak | én metode per felt | Én validering og ingen delvis oppdatering når skjemaet endrer flere felt. Færre metoder å vedlikeholde. |
| Kobling med `int? HousingUnitId` | navigasjonsegenskap `HousingUnit`; mange-til-mange | Enklest. BoardCase kjenner ikke HousingUnit-klassen. Eksistens kontrolleres i tjenesten (M2B). |

## Lagring med EF Core og SQLite (M1C)

- **`SameieHubDbContext`** (Infrastructure/Persistence) konfigurerer `HousingUnit` med Fluent API: `Id` er primærnøkkel (autoinkrement i SQLite), `Address` er påkrevd og `HousingType` lagres som tekst. Domain har ingen EF-attributter. EF fyller `private set`-properties og bruker konstruktøren `HousingUnit(string address)` ved lesing.
- **`EfHousingUnitRepository`** implementerer `IHousingUnitRepository`. Hver metode lager en kortlevd `DbContext` fra `IDbContextFactory`. Lesing bruker `AsNoTracking`. `UpdateAsync` bruker `Update()` fordi enheten kommer fra en annen kontekst.
- **Plassering:** `%LocalAppData%\SameieHub\sameiehub.db` (`DatabaseLocation`). Mappen opprettes ved oppstart. Plasseringen er fast, slik at backup og gjenoppretting (M5) vet hvor filen ligger. Filen ligger utenfor repoet, og `.gitignore` utelukker `*.db`.
- **Oppstart:** `Program.cs` kaller `MigrateSameieHubDatabaseAsync()`, som kjører `Database.MigrateAsync()`. Migreringene er eneste måte skjemaet opprettes på; `EnsureCreated()` brukes ikke.
- **Skjemaendring:** `dotnet ef migrations add <Navn> --project src/SameieHub.Infrastructure --output-dir Persistence/Migrations` (verktøyet er pinnet i `dotnet-tools.json`).

### Beslutning: DbContext og levetid
| Alternativ | Vurdering |
|---|---|
| `AddDbContext` (scoped) | I Blazor Server varer en scope hele brukerøkten (kretsen). Én langlevd kontekst gir utdaterte data og samtidighetsproblemer. Forkastet. |
| **`AddDbContextFactory` + kortlevd kontekst per repository-kall** | Valgt. Trygt og enkelt. Repository og `HousingUnitService` er scoped, men holder bare fabrikken. |

### Beslutning: Id og EF Core
EF Core tildeler `Id` ved `SaveChangesAsync` og setter den på objektet (verifisert i `EfHousingUnitRepositoryTests`). `EfHousingUnitRepository` kaller derfor ikke `AssignId()`; den brukes bare av fake-repoet. Svakheter: `AssignId` er offentlig, og EF og fake setter Id på ulike måter, men begge oppfyller kontrakten «Id er satt etter `AddAsync`», som begge er testet.

### Beslutning: lengder
Ingen maksimal lengde i databasen: SQLite håndhever ikke lengde, og grensene håndheves i `HousingUnit`.

## Brukergrensesnitt (M1D)

- Blazor-komponentene bruker `HousingUnitService` via `@inject`. De kjenner verken `DbContext` eller repository.
- Rendermodus: Interactive Server uten prerendering (`App.razor`). Alternativet, prerendering, ville kjørt `OnInitializedAsync` og dermed databasespørringen to ganger per sidevisning. For en lokal app uten søkemotorer gir prerendering ingen nytte.
- Feilhåndtering ved UI-grensen: `HousingUnitForm` og sidene fanger feil, logger dem (`ILogger`) og viser en norsk melding. `ArgumentException` (domeneregel) og `KeyNotFoundException` (enhet fjernet) får egne meldinger; andre feil logges med full detalj.
- Skjemavalidering: bare adressen har `[Required]` i `HousingUnitFormModel`. Alle andre regler kommer fra domenet: skjemaet fanger `ArgumentException`, leser `ParamName` og viser en norsk melding (`HousingUnitFieldMessages`) ved riktig felt. Se M1E.
- Databasesti kan overstyres med konfigurasjonsnøkkelen `Database:Path` (miljøvariabel `Database__Path`). Brukes til isolert testing.
- **Databasevalg (2.0, M1):** `DatabaseSelection` i `Web/Hosting` avgjør databasen før noe opprettes. Utviklingsstart bruker `%LOCALAPPDATA%\SameieHubDev`, ferdige Windows-versjoner den ordinære mappen som før, og testversjoner nektes den. Valget bruker byggemerket for publisert Windows-program og versjonsnummeret, ikke `ASPNETCORE_ENVIRONMENT`, som kan være satt til hva som helst. Alternativet, bare å endre `launchSettings.json`, ble forkastet fordi det ikke gjelder `dotnet run --no-launch-profile` eller en direkte start av programfilen. Banen sammenlignes også slik Windows løser den opp (`RealFilePath`, med `GetFinalPathNameByHandle`), fordi tekstsammenligning ikke ser junctions og korte navn.
- **Testversjoner og installasjon (2.0, M1):** en installasjonsfil for en testversjon installerer bare der SameieHub mangler, eller over en installasjon en testversjon har merket. Alternativene var egen `AppId` for testversjoner (to installasjoner side om side, men ny installasjonsidentitet og delte navn på snarvei og låser) og å tolke det installerte versjonsnummeret (utrygt, siden versjon 1 heter `1.0.0-kodehode`). Et positivt merke feiler på den trygge siden.

### Migreringer
- `InitialCreate` (M1C): tabellen `HousingUnits` med `Id` og `Address`.
- `AddHousingUnitDetails` (M1E): legger til de nye kolonnene (alle valgfrie, unntatt `IsActive` som er `NOT NULL` med standard `true`). Eksisterende rader beholdes, og får `IsActive = true`. Migreringen er testet fra `InitialCreate`-skjemaet med rader satt inn før oppgraderingen (`HousingUnitMigrationTests`). Eksisterende migreringer endres aldri.

## Permanent sletting av boenheter (M1F)

- **Kontrakt:** `IHousingUnitRepository.DeleteAsync(int id)` returnerer `true` hvis en boenhet ble slettet og `false` hvis Id-en ikke finnes. `HousingUnitService.DeleteAsync(id)` kaster `KeyNotFoundException` for ukjent Id (som de andre tjenestemetodene) og `HousingUnitInUseException` (Domain) hvis andre poster refererer til boenheten. Deaktivering og reaktivering er uendret.
- **Hva som slettes:** raden i `HousingUnits`. Eier- og kontaktopplysningene er kolonner i samme rad og forsvinner dermed med den (testet).
- **Referanseintegritet:** tilkoblingen bruker `Foreign Keys=True`, slik at SQLite alltid håndhever fremmednøkler. Fremmednøkler konfigureres med `OnDelete(DeleteBehavior.Restrict)`: **aldri cascade**. Sletting av en refert boenhet gir SQLite-feil 19, og `EfHousingUnitRepository` oversetter den til `HousingUnitInUseException`. Hvordan feilen kjennes igjen er beskrevet under «Fremmednøkkelfeil» i M2C-avsnittet. `try/catch` er her berettiget fordi feilen kan håndteres (UI viser en forståelig melding).
- **Id-er gjenbrukes ikke:** `Id` er `INTEGER PRIMARY KEY AUTOINCREMENT`, så SQLite husker høyeste brukte Id selv om den siste raden slettes (testet). Koden setter aldri Id-er manuelt.
- **Blokkering testet mot ekte relasjon (M2C):** `BoardCases.HousingUnitId` er en ekte fremmednøkkel, og `BoardCaseRelationTests` viser at sletting av en boenhet med styresaker blokkeres. De simulerte testene fra M1F er erstattet. Relasjonen fra `TaskItem` er testet i M3C (`TaskItemRelationTests`).
- **Personvern:** logger inneholder bare Id-en til boenheten, aldri adresse eller eierinformasjon.

| Beslutning | Alternativer | Begrunnelse |
|---|---|---|
| `DeleteAsync` returnerer `bool` | kaste unntak for ukjent Id i repository; ta imot entitet | Repository melder bare fakta; tjenesten bestemmer at ukjent Id er en feil. Ingen ekstra spørring først i tjenesten. |
| Blokkering via databasens fremmednøkkel | sjekke i tjenesten før sletting | Databasen er den eneste som garantert vet om alle referanser, også ved samtidige endringer. Ingen duplisert regel som må vedlikeholdes for hver ny tabell. |
| Ingen cascade delete | cascade | Styresaker og oppgaver er historikk og skal aldri forsvinne som bivirkning. |
| Aktive og inaktive kan slettes | bare inaktive | Feilregistrerte enheter er ofte aktive; bekreftelsen i UI beskytter mot uhell. |

## Styresaktjeneste og repository (M2B)

```mermaid
graph LR
    Service["BoardCaseService<br/>(Domain)"] --> BoardRepo["IBoardCaseRepository<br/>(Domain)"]
    Service --> UnitRepo["IHousingUnitRepository<br/>(Domain)"]
    Service --> Time["TimeProvider<br/>(.NET)"]
    FakeRepo["FakeBoardCaseRepository<br/>(Tests)"] -.implementerer.-> BoardRepo
    EfRepo["EF Core-repository<br/>(Infrastructure, M2C)"] -.implementerer.-> BoardRepo
```

- **`IBoardCaseRepository`** er lite: `AddAsync`, `GetByIdAsync`, `GetAllAsync`, `UpdateAsync` og `DeleteAsync(id)` (returnerer `false` for ukjent Id). Ingen generisk repository.
- **`BoardCaseService`** (konstruktør: begge repositoryene og `TimeProvider`):
  `RegisterAsync`, `GetByIdAsync`, `GetAllAsync`, `UpdateDetailsAsync`, `ChangeHousingUnitAsync`, `ChangeStatusAsync`, `RegisterDecisionAsync`, `ClearDecisionAsync` og `DeleteAsync`. Domeneklassen eier reglene; tjenesten henter saken, kaller domenemetoden med tidspunktet og lagrer. Ukjent sak gir `KeyNotFoundException`.
- **DI (M2C):** `IBoardCaseRepository` registreres i `AddSameieHubInfrastructure`, og `BoardCaseService` og `TimeProvider.System` i `Program.cs`, som `HousingUnitService`.

### Kobling til boenhet
Domain kjenner bare `int? HousingUnitId`. Tjenesten kontrollerer referansen via `IHousingUnitRepository`:

| Situasjon | Resultat |
|---|---|
| `HousingUnitId = null` | OK. Saken gjelder hele sameiet. |
| Ny kobling (ved registrering, eller en annen enn dagens) til en **eksisterende og aktiv** boenhet | OK |
| Ny kobling til ukjent boenhet | `ArgumentException`, `ParamName = "HousingUnitId"`, ingenting endres |
| Ny kobling til inaktiv boenhet | Samme feil |
| Uendret kobling til en boenhet som senere er deaktivert | **Beholdes**, ingen kontroll. Andre felt kan redigeres som vanlig. |
| Kobling fjernes (`null`) | Alltid tillatt |

Kontrollen skjer før domenemetoden endrer noe, og domenemetoden er alt-eller-ingenting, så ugyldig input gir aldri delvis oppdatering. Feilen skiller ikke «finnes ikke» fra «inaktiv» i parameternavnet; meldingen (engelsk) gjør det. UI viser én norsk melding ved feltet (M2D).

### Tidsstempler
- Tjenesten henter tiden fra `TimeProvider` (`GetUtcNow().UtcDateTime`, alltid UTC) og sender den til domenet. `DateTime.UtcNow` brukes ikke i koden; tester styrer klokken med `ManualTimeProvider`.
- `CreatedAt` settes ved opprettelse og endres aldri. `UpdatedAt` er lik `CreatedAt` til første endring.
- `UpdatedAt` settes **bare når noe faktisk endres**. Ingenting skjer ved: ugyldig input (kaster før noe tilordnes), uendrede verdier (sammenlignes etter normalisering, så «  Tittel » mot «Tittel» er uendret), samme status, samme vedtak, og `ClearDecision` uten vedtak.
- En `now` som ikke er UTC avvises (`ArgumentException`, `ParamName = "now"`).
- Det finnes ingen hendelseslogg. `CreatedAt` og `UpdatedAt` forteller bare når saken ble opprettet og sist endret, ikke hva som ble endret eller av hvem (se M2E).

### Sletting (foreløpig)
- `DeleteAsync(id)` i tjenesten: `KeyNotFoundException` for ukjent Id, ellers sletter den og lar `BoardCaseInUseException` boble opp hvis repoet melder at andre poster refererer til saken.
- Kontrakten er implementert i `EfBoardCaseRepository` (M2C). Det er ingen cascade. Fremmednøkkelen fra `TaskItem` til `BoardCase` er konfigurert med `DeleteBehavior.Restrict` (M3C). `EfBoardCaseRepository.DeleteAsync` oversetter allerede fremmednøkkelbrudd til `BoardCaseInUseException`, og dette er testet mot en ekte `TaskItem`-referanse i M3C (`TaskItemRelationTests`).
- Fake-repoet har `IsDeletionBlocked` for å teste at feilen når frem. Mot databasen er den samme blokkeringen testet med ekte oppgaver (M3C).
- Sletting av en **boenhet** som styresaker refererer til blokkeres av fremmednøkkelen fra `BoardCase.HousingUnitId` (`Restrict`) og er testet i M2C.

### Beslutninger (M2B)
| Beslutning | Alternativer | Begrunnelse |
|---|---|---|
| `UpdatedAt` er ikke-null og lik `CreatedAt` ved opprettelse | `null` til første endring | Ingen nullhåndtering; kan sorteres på «sist endret» uten spesialtilfelle. |
| Domenemetodene tar `now` som parameter | tjenesten setter `UpdatedAt` etter at metoden har returnert `bool`; `TimeProvider` i entiteten | Domenet avgjør selv hva som er en reell endring, og kan ikke glemme å oppdatere tidsstempelet. Ingen tidskilde i entiteten. |
| `ChangeHousingUnitAsync` finnes ved siden av `UpdateDetailsAsync` | bare `UpdateDetailsAsync` | Enkelt kall for «knytt til/fjern boenhet», uten at kalleren må bygge hele `BoardCaseDetails`. Bruker `BoardCase.ToDetails()` og samme kontroll. |
| Ny kobling krever aktiv boenhet; eksisterende kobling beholdes | alltid tillate inaktive; alltid kreve aktive | Historikk skal ikke gå tapt når en boenhet deaktiveres, men nye saker skal ikke knyttes til boenheter som ikke lenger er i bruk. |
| Referansekontroll i tjenesten | fremmednøkkel alene | Gir en forståelig feil før lagring. Fremmednøkkelen er likevel siste sikring (testet i M2C). |
| `BoardCaseInUseException` finnes allerede | innføre den i M3 | Kontrakten er da ferdig, og UI (M2D) kan håndtere den. |

## Lagring av styresaker (M2C)

### Tabellen `BoardCases`
| Kolonne | SQLite-type | Mapping |
|---|---|---|
| `Id` | `INTEGER` | Primærnøkkel, `AUTOINCREMENT` (Id gjenbrukes ikke). Satt på objektet etter `SaveChangesAsync`. |
| `Title` | `TEXT NOT NULL` | |
| `Description`, `Decision`, `Notes` | `TEXT` | Valgfrie |
| `Status`, `Priority` | `TEXT NOT NULL` | Enum som tekst (`HasConversion<string>`), f.eks. `InProgress`, `High` |
| `CreatedAt`, `UpdatedAt` | `TEXT NOT NULL` | UTC, se under |
| `MeetingDate` | `TEXT` | `DateOnly?` lagres av EF som `yyyy-MM-dd` |
| `HousingUnitId` | `INTEGER` | Valgfri fremmednøkkel til `HousingUnits(Id)` |

Mappingen ligger i `SameieHubDbContext` (Fluent API). `BoardCase` har ingen EF-attributter, beholder `private set`, og har en privat parameterløs konstruktør som bare EF bruker. Det er ingen navigasjonsegenskaper: relasjonen er konfigurert med `HasOne<HousingUnit>().WithMany().HasForeignKey(...)`, så `BoardCase` kjenner fortsatt bare `int? HousingUnitId`.

### Fremmednøkkel til boenhet
- `FK_BoardCases_HousingUnits_HousingUnitId` med `ON DELETE RESTRICT` og en indeks på kolonnen. Ingen cascade og ingen automatisk nullstilling.
- `NULL` betyr at saken gjelder hele sameiet. Databasen krever ikke at en referert boenhet er aktiv; den regelen ligger i `BoardCaseService` (ny kobling).
- Ugyldig referanse (ukjent boenhet) avvises av databasen med `DbUpdateException` (SQLite 787) også hvis tjenesten omgås. Dette oversettes ikke til noen annen feil.
- En boenhet som har styresaker kan ikke slettes (`HousingUnitInUseException`). Den kan slettes når koblingen er fjernet eller styresaken slettet.

### Fremmednøkkelfeil
Feilen kjennes igjen på SQLites **utvidede feilkode**, ikke på meldingsteksten (`SqliteConstraintErrors.IsForeignKeyViolation`). Målt mot SQLite:

| Situasjon | Utvidet kode |
|---|---|
| Sette inn/oppdatere rad med referanse til manglende rad | 787 (`SQLITE_CONSTRAINT_FOREIGNKEY`) |
| Slette en rad som andre refererer til, med `ON DELETE RESTRICT` | **1811** (`SQLITE_CONSTRAINT_TRIGGER`) |
| Unique / primærnøkkel / not null | 2067 / 1555 / 1299 (ikke fremmednøkkel) |

Nøkkelpunkt: RESTRICT rapporteres som 1811, ikke 787. Forventningen om bare 787 var grunnen til at M1F først måtte bruke meldingsteksten. Sjekken godtar nå 787 og 1811 (med feilkode 19) og er felles for `EfHousingUnitRepository` og `EfBoardCaseRepository`. Databasen har ingen andre triggere, så 1811 betyr her alltid en begrenset fremmednøkkel. (Skjerpet i M3C: 1811 godtas nå bare når meldingen også nevner «FOREIGN KEY».) Andre databasefeil oversettes ikke til fremmednøkkelfeil (enhetstestet). Dermed erstatter den M1F-sjekken som brukte meldingsteksten.

### UTC for tidsstempler
- Domenet garanterer UTC (`DateTimeKind.Utc`, kontrollert i konstruktøren og i endringsmetodene).
- SQLite lagrer `DateTime` som tekst uten tidssone (`2026-11-18 10:30:00`), og EF leser den tilbake som `Unspecified`. En enkel `ValueConverter` (`DateTime.SpecifyKind(value, Utc)` ved lesing) gjør at verdiene alltid får `Kind = Utc`. Ingen tidssonekonvertering skjer, så klokkeslettet endres aldri.
- Presisjon: 7 desimaler (100 ns), og verdiene er identiske før og etter lagring (testet).
- `CreatedAt` beholdes ved endring, og `UpdatedAt` endres ikke ved lesing (testet).

### Repository
`EfBoardCaseRepository` følger `EfHousingUnitRepository`: en kortlevd `DbContext` per operasjon fra `IDbContextFactory`, `AsNoTracking` ved lesing, `Update()` for frakoblede entiteter, og `DeleteAsync` som returnerer `false` for ukjent Id.

### Migreringer
`AddBoardCases` oppretter bare tabellen og indeksen; eksisterende tabeller og rader røres ikke. Testet fra en tom database og fra en database på `AddHousingUnitDetails`-skjemaet (M1F) med boenheter og personopplysninger, som er uendrede etter migreringen (`BoardCaseMigrationTests`). Eksisterende migreringer er ikke endret, og `EnsureCreated()` brukes ikke.

### Ikke implementert i M2C
- **Endringshistorikk:** det finnes bare `CreatedAt` og `UpdatedAt`. Ingen logg over statusendringer, vedtak eller hvem som endret hva. Dette gjelder fortsatt.
- Blazor-sider for styresaker (kom i M2D).
- Fremmednøkkel fra `TaskItem` (kom i M3C).

## Brukergrensesnitt for styresaker (M2D)

- **Sider** (`Components/Pages/BoardCases/`): `BoardCaseList`, `BoardCaseDetail`, `BoardCaseCreate`, `BoardCaseEdit` og det delte `BoardCaseForm`. Alle bruker `BoardCaseService` og (for boenhetsvalg og visning) `HousingUnitService`; ingen bruker `DbContext` eller repository direkte.
- **Filter og sortering ligger i Domain** (`BoardCaseFilter`, `BoardCaseFilterCriteria`, `BoardCaseSorting`, `BoardCaseSortOrder`), som `HousingUnitFilter`. Alle saker leses og filtreres i minnet, fordi antallet saker i et lite sameie er lite. Dette gir testbar logikk uten UI og uten spørrelag.
- **Saksnummer** er `Id`. Søk på tall matcher saksnummeret eksakt (så «2» ikke finner sak 12); ellers søkes tittel og beskrivelse.
- **Status og vedtak** håndheves av domenet; UI omgår aldri reglene. Hver handling på detaljsiden (`RunActionAsync`) fanger `ArgumentException` og `InvalidOperationException` (regelbrudd) og viser en norsk melding som er skrevet for akkurat den handlingen. `KeyNotFoundException` gir «finnes ikke lenger», og alle andre feil logges (kun unntaket, aldri vedtaksteksten) og gir en generell databasemelding. `InvalidOperationException` brukes av domenet for regelbrudd; ekte databasefeil er `SqliteException`/`DbUpdateException` og blir derfor ikke feiltolket som regelbrudd.
- **Boenhetsvalg i skjemaet:** siden bestemmer hvilke boenheter som tilbys (`BoardCaseCreate`: aktive; `BoardCaseEdit`: aktive pluss den koblede, selv om den er deaktivert). Skjemaet (`BoardCaseForm`) mottar bare listen. Tjenesten kontrollerer fortsatt at en ny kobling er aktiv.
- **Feil ved feltet:** `ParamName` fra domenet/tjenesten (`Title`, `Description`, `Priority`, `MeetingDate`, `HousingUnitId`, `Notes`) slås opp i `BoardCaseFieldMessages` for en norsk melding ved riktig felt, som for boenheter. Bare tittel har `[Required]` i skjemamodellen.
- **Norsk dato og tid:** `NorwegianDateFormat` viser UTC-tider i norsk tid (`Europe/Oslo`, reservevei `W. Europe Standard Time`) som `dd.MM.yyyy HH:mm`, og datoer som `dd.MM.yyyy`. Lagring er uendret (UTC).
- **Boenhetens detaljside** henter alle saker og viser de som har `HousingUnitId` lik boenhetens Id (nyeste først). Beskyttelsen mot sletting av boenheter med styresaker er uendret (fremmednøkkel, M2C).
- Ikke i M2D: endringshistorikk, oppgavekobling (M3). Vedtaksdato og snarvei fra boenhet kom i M2E. Utseendet på liste og detaljside ble endret i M5D, se [REDESIGN_PLAN.md](REDESIGN_PLAN.md).

## Vedtaksdato og snarvei fra boenhet (M2E)

### Vedtaksdato
- `BoardCase.DecisionDate` (`DateOnly?`) er datoen styret fattet vedtaket. Den er ikke opprettelsesdatoen, endringsdatoen eller møtedatoen, og den gjettes aldri ut fra dem. Eksisterende saker har `NULL`.
- **Regler:**
  - Datoen finnes bare sammen med et vedtak. `RegisterDecision(text, decisionDate, now)` krever vedtakstekst og er det eneste stedet datoen settes.
  - Datoen kan stå tom selv om vedtak er registrert, og den kan korrigeres (samme metode, ny dato). Én metode registrerer og korrigerer både tekst og dato, så ugyldig input aldri gir delvis oppdatering (alt valideres før noe tilordnes).
  - `null` som dato tømmer datoen. Kalleren sender derfor alltid med den ønskede datoen; det finnes ingen standardverdi som kunne slette en dato ved et uhell.
  - `ClearDecision(now)` fjerner vedtaket **og** datoen. Den er fortsatt ikke tillatt mens saken er `Decided`.
  - `Decided` krever fortsatt vedtakstekst, men ikke dato.
  - Gyldig område er 01.01.2000–31.12.2100 (som møtedato). Det finnes ingen sammenheng med opprettelsestidspunktet, fordi et vedtak kan ha blitt fattet før saken ble registrert; heller ingen regel mot fremtidige datoer.
  - `UpdatedAt` settes bare ved en reell endring (ny tekst eller ny dato), via `TimeProvider` i tjenesten. Samme tekst og dato gir ingen endring.
- **Database:** migreringen `AddBoardCaseDecisionDate` legger til én nullable `TEXT`-kolonne (`yyyy-MM-dd`). Eksisterende saker beholdes uendret (testet fra `AddBoardCases`-skjemaet med saker, vedtak og tider).
- **UI:** vedtakskortet på styresakens detaljside viser vedtaksteksten og «Vedtaksdato: dd.MM.yyyy» (eller «Ikke registrert») i en tydelig boks, og har et datofelt ved siden av vedtaksteksten. Ugyldig dato gir «Vedtaksdatoen må være mellom 01.01.2000 og 31.12.2100.» uten å endre noe lagret.

### Snarvei «Registrer styresak» fra boenhet
- Boenhetens detaljside har knappen «Ny styresak» (het «Registrer styresak» i M2E) i seksjonen «Styresaker», som åpner `/styresaker/ny?boenhet={id}`. Knappen vises **ikke** for inaktive boenheter.
- Registreringssiden stoler ikke på ID-en i adressen: den forhåndsvelger boenheten bare hvis den finnes i listen over **aktive** boenheter. Ellers vises «Boenheten fra lenken finnes ikke eller er inaktiv, så den er ikke valgt …» og skjemaet starter på «Hele sameiet».
- Forhåndsvalget er bare et startforslag. Ved lagring gjelder tjenestens og domenets validering som før (ny kobling krever aktiv boenhet), så en manipulert adresse kan ikke omgå reglene.
- Eksisterende saker knyttet til inaktive boenheter fungerer som før (kobling beholdes, vises som «(inaktiv)», kan redigeres).

### Endringshistorikk (ikke implementert)
`CreatedAt` og `UpdatedAt` forteller **ikke** hvilke endringer som ble gjort eller av hvem; de kan ikke brukes som protokoll. Hvis SameieHub skal brukes til formell protokollføring kan en hendelseshistorikk (egen tabell med tidspunkt, type endring og gamle/nye verdier) vurderes senere. Den er bevisst ikke laget nå.

### Gjenstår etter M2 (M2 er godkjent)
1. ~~**Oppgavekobling (M3):**~~ gjort i M3C: fremmednøkkel fra `TaskItem` til `BoardCase` med `Restrict`, og `BoardCaseInUseException` testet mot ekte referanse.
2. ~~**Dashboard (M4):**~~ gjort.
3. **Endringshistorikk** er fortsatt ikke laget. Møtene (se til slutt) har egne bevarte referatversjoner.

## Domenemodell: TaskItem (M3A)

`TaskItem` er en oppgave. Vedlikehold er en **kategori** av oppgaver, ikke et eget system. Domeneklassen (M3A) og repository-kontrakt og tjeneste (M3B) finnes; database (M3C) og UI (M3D) finnes.

| Felt | Type | Regel |
|---|---|---|
| `Id` | `int` | Satt av lagringen via `AssignId` (som de andre modulene) |
| `Title` | `string` | Obligatorisk, trimmes, maks 200 tegn |
| `Description` | `string?` | Valgfri, maks 4000 tegn |
| `Category` | `TaskItemCategory` | `General` (Generell) eller `Maintenance` (Vedlikehold). Standard `General` |
| `Status` | `TaskItemStatus` | `NotStarted` (Ikke startet), `InProgress` (Pågår), `Completed` (Fullført). Standard `NotStarted` |
| `Priority` | `TaskItemPriority` | `Low`, `Normal`, `High`. Standard `Normal` |
| `DueDate` | `DateOnly?` | Valgfri kalenderdato mellom 2000-01-01 og 2100-12-31 |
| `AssignedTo` | `string?` | Valgfritt navn på ansvarlig, maks 100 tegn. Bare en tekst, ikke en kobling til en person |
| `HousingUnitId` | `int?` | Valgfri; `null` = ingen boenhet; ellers positiv Id |
| `BoardCaseId` | `int?` | Valgfri; `null` = ingen styresak; ellers positiv Id |
| `CreatedAt` | `DateTime` | UTC, settes ved opprettelse, endres aldri |
| `UpdatedAt` | `DateTime` | UTC. Lik `CreatedAt` til oppgaven endres. Settes bare ved en reell endring |
| `CompletedAt` | `DateTime?` | UTC. Satt bare når status er `Completed` |
| `Notes` | `string?` | Valgfri, maks 2000 tegn |

Alle felt har `private set`. Tekst trimmes, og blank valgfri tekst blir `null`. Feil gir `ArgumentException` (eller `ArgumentOutOfRangeException`) der `ParamName` er feltnavnet, som for `HousingUnit` og `BoardCase`. Enum-verdier starter på 1, så `default` (0) avvises.

**Metoder:** `new TaskItem(details, createdAt)`, `UpdateDetails(details, now)`, `ChangeStatus(status, now)`, `IsOverdue(today)`, `ToDetails()` og `AssignId(id)`. `TaskItemDetails` (record) samler tittel, beskrivelse, kategori, prioritet, frist, ansvarlig, boenhet, styresak og merknader. `UpdateDetails` er alt-eller-ingenting (alt valideres før noe tilordnes) og endrer verken status eller `CompletedAt`.

### Status og fullføring
- **Start**, **fullfør** og **gjenåpne** er alle `ChangeStatus`. Hvilken som helst status kan endres til hvilken som helst annen, slik at registreringsfeil kan rettes. Det finnes ingen egne `Start`/`Complete`/`Reopen`-metoder.
- Fra en ikke-fullført status til `Completed`: `CompletedAt` settes til tidspunktet som sendes inn (`now`, UTC).
- Ut av `Completed` (gjenåpning, til `InProgress` eller `NotStarted`): `CompletedAt = null`. En ny fullføring gir et nytt tidspunkt.
- Samme status på nytt endrer verken `CompletedAt` eller `UpdatedAt`.
- Dermed gjelder alltid: `Status == Completed` hvis og bare hvis `CompletedAt != null`. Det lagres ingen historikk over tidligere fullføringer.
- En `now` som ikke er UTC avvises (`ArgumentException`, `ParamName = "now"`). Tiden hentes av tjenesten via `TimeProvider` (M3B); domenet kaller aldri klokken selv.

### Forfalt
`IsOverdue(DateOnly today)` er true når oppgaven **ikke er fullført**, **har en frist** og **fristen er tidligere enn `today`**. Frist i dag er ikke forfalt før neste dag. En fullført oppgave er aldri forfalt, og en gjenåpnet oppgave med passert frist er forfalt igjen. Dagens dato sendes inn (`DateOnly`), så metoden kan testes uten klokke og bruker ikke `DateTime.Today`. Forfalt er en **beregnet egenskap** som ikke lagres i SQLite.

### Koblinger
- En oppgave kan være uten kobling, knyttet til én boenhet, til én styresak, eller til begge. Koblingene er uavhengige: oppgavens boenhet trenger ikke være lik styresakens boenhet, og styresaken kan gjelde hele sameiet.
- Domenet kjenner bare `int?` (positive Id-er), uten navigasjonsegenskaper, som `BoardCase.HousingUnitId`.
- **M3B (tjenesten, gjort):** kontrollerer at refererte objekter finnes. En **ny** kobling til en boenhet krever en **aktiv** boenhet; en **uendret** eksisterende kobling til en senere deaktivert boenhet beholdes og kan fortsatt redigeres (samme regel som for styresaker). Ny kobling til en styresak krever at den finnes (alle statuser er tillatt).
- **M3C (database, gjort):** fremmednøkler til `HousingUnits` og `BoardCases` med `DeleteBehavior.Restrict` (aldri cascade). Da blokkeres sletting av en boenhet eller styresak som har oppgaver, via `HousingUnitInUseException` og `BoardCaseInUseException`.

### Beslutninger (M3A)
| Beslutning | Alternativer | Begrunnelse |
|---|---|---|
| Egen `TaskItemPriority` | gjenbruke `BoardCasePriority` | Samme tre verdier, men oppgaver og styresaker utvikler seg uavhengig, og `TaskItem` slipper å kjenne et styresakbegrep. Koster tre linjer. |
| Enum-navn med `TaskItem`-prefiks (`TaskItemStatus`, `TaskItemCategory`) | `TaskStatus`, `TaskCategory` | `TaskStatus` kolliderer med `System.Threading.Tasks.TaskStatus` (implisitt `using`). Prefikset gir også samme navngivning for alle tre. |
| `CompletedAt` styres av `ChangeStatus` | egen `Complete()`/`Reopen()`, eller felt som settes utenfra | Én metode, én regel, og invarianten «fullført ⇔ `CompletedAt` finnes» kan ikke brytes. |
| Gjenåpning går til hvilken som helst ikke-fullført status | alltid `InProgress` | Enklere og lar brukeren rette feil. |
| `AssignedTo` er tekst | eget personobjekt | Nok for v1.0; ingen personregister. |
| Hjelpemetodene for normalisering er kopiert privat inn i `TaskItem` | felles baseklasse/hjelpeklasse | Fire–fem små metoder per klasse. En felles hjelper ville gitt en refaktorering av M1/M2 uten stor gevinst; kan vurderes senere. |

## Oppgavetjeneste og repository (M3B)

```mermaid
graph LR
    Service["TaskItemService<br/>(Domain)"] --> TaskRepo["ITaskItemRepository<br/>(Domain)"]
    Service --> UnitRepo["IHousingUnitRepository<br/>(Domain)"]
    Service --> CaseRepo["IBoardCaseRepository<br/>(Domain)"]
    Service --> Time["TimeProvider<br/>(.NET)"]
    FakeRepo["FakeTaskItemRepository<br/>(Tests)"] -.implementerer.-> TaskRepo
    EfRepo["EF Core-repository<br/>(Infrastructure, M3C)"] -.implementerer.-> TaskRepo
```

- **`ITaskItemRepository`** har samme lille kontrakt som `IBoardCaseRepository`: `AddAsync` (tilordner positiv Id), `GetByIdAsync`, `GetAllAsync`, `UpdateAsync` og `DeleteAsync(id)` (`true` ved sletting, `false` for ukjent Id). Ingen generisk repository.
- **`TaskItemService`** (konstruktør: de tre repositoryene og `TimeProvider`): `RegisterAsync`, `GetByIdAsync`, `GetAllAsync`, `UpdateDetailsAsync`, `ChangeHousingUnitAsync`, `ChangeBoardCaseAsync`, `ChangeStatusAsync`, `DeleteAsync`, `GetToday()` og `GetOverdueAsync()`. Domeneklassen eier reglene; tjenesten henter oppgaven, kontrollerer referanser, kaller domenemetoden med tiden og lagrer. Ukjent oppgave gir `KeyNotFoundException`.
- Registrert i DI i M3C sammen med `EfTaskItemRepository` (`ITaskItemRepository` og `TaskItemService`).

### Kontroll av koblinger
| Situasjon | Resultat |
|---|---|
| Boenhet `null` / styresak `null` | OK |
| Ny kobling til **eksisterende og aktiv** boenhet | OK |
| Ny kobling til ukjent eller inaktiv boenhet | `ArgumentException`, `ParamName = "HousingUnitId"` |
| Uendret kobling til en boenhet som senere er deaktivert | **Beholdes**; andre felt kan redigeres, status kan endres |
| Ny kobling til **eksisterende** styresak (alle statuser, også `Closed`) | OK |
| Ny kobling til ukjent styresak | `ArgumentException`, `ParamName = "BoardCaseId"` |
| Koblinger fjernes (`null`) | Alltid tillatt |
| Både boenhet og styresak | OK. Uavhengige: styresakens boenhet kopieres aldri, og styresaken kan gjelde en annen boenhet eller hele sameiet |

Bare **endrede** koblinger kontrolleres (`details.HousingUnitId != task.HousingUnitId`), som i `BoardCaseService`.

### Atomisk oppdatering
`UpdateDetailsAsync` kontrollerer først en endret boenhetskobling, så en endret styresakskobling, og først deretter kalles `TaskItem.UpdateDetails`, som validerer alle øvrige felt før noe tilordnes. Alt skjer før `UpdateAsync` lagrer, så hvis én verdi er ugyldig (en av referansene eller et vanlig felt) endres ingenting, også når begge referansene endres samtidig. `ChangeHousingUnitAsync` og `ChangeBoardCaseAsync` bruker samme vei via `TaskItem.ToDetails()`.

### Tid, status og tidsstempler
- Tiden kommer fra `TimeProvider` (`GetUtcNow().UtcDateTime`, alltid UTC). `CreatedAt` settes ved registrering og endres aldri. `UpdatedAt` endres bare ved reell endring. `CompletedAt` settes ved overgang til `Completed` og fjernes ved gjenåpning; samme status på nytt endrer ingenting. Redigering av en fullført oppgave er tillatt og beholder `CompletedAt`. Det finnes ingen statushistorikk.

### Forfalt og «i dag»
- `GetToday()` gir dagens dato i **norsk tid** (`NorwegianTime.DateOf`, `Europe/Oslo`), ikke systemets tidssone og ikke UTC-dato. Nær midnatt kan norsk dato være en dag foran UTC (testet for vinter og sommertid). Tiden hentes fra `TimeProvider`, så tester styrer «i dag» med `ManualTimeProvider`.
- `GetOverdueAsync()` leser alle oppgaver og filtrerer i minnet med `TaskItem.IsOverdue(GetToday())`, tidligste frist først. Antallet er lite, så det finnes ingen eget repository-spørsmål. Oversikt og dashboard kan bruke samme to metoder (`GetToday()` per rad, `GetOverdueAsync().Count` for telling). Forfalt lagres aldri i databasen, og det finnes ingen dashboardtjeneste.
- `NorwegianTime` ligger i Domain og brukes også av `NorwegianDateFormat` i Web (den hadde en egen kopi av tidssoneoppslaget; den er fjernet).

### Sletting
`DeleteAsync` kaster `KeyNotFoundException` for ukjent Id og sletter ellers bare oppgaven. Boenheten og styresaken den peker på berøres aldri, og det er ingen cascade. Oppgaver blir ikke referert av andre tabeller, så ingen `InUse`-unntak trengs. Bekreftelsen i brukergrensesnittet kom i M3D.

## Oppgaver i databasen (M3C)

- **Tabell:** `TaskItems` (migrering `AddTaskItems`). Mappingen er Fluent API i `SameieHubDbContext.ConfigureTaskItem`, samme mønster som `BoardCase`. `TaskItem` har en privat parameterløs konstruktør som bare EF Core bruker.
- **To valgfrie, ekte fremmednøkler:** `HousingUnitId` → `HousingUnits.Id` og `BoardCaseId` → `BoardCases.Id`, begge `DeleteBehavior.Restrict`. Ingen cascade, ingen automatisk nullstilling og ingen navigasjonsegenskaper. Oppgaven og styresaken trenger ikke gjelde samme boenhet. EF lager hver sin indeks på de to fremmednøklene; det er ingen indeks på `DueDate`.
- **Sletting:** en boenhet eller styresak med oppgaver kan ikke slettes (`HousingUnitInUseException`, `BoardCaseInUseException`), og ingenting slettes. Når koblingen fjernes (`ChangeHousingUnitAsync`/`ChangeBoardCaseAsync` med `null`) eller oppgaven slettes, kan boenheten/styresaken slettes. Sletting av en oppgave påvirker aldri boenhet eller styresak. Ugyldig Id direkte mot repositoryet gir `DbUpdateException` (SQLite 787), men tjenesten stopper det først.
- **Klassifisering av feil:** RESTRICT-brudd ved sletting rapporteres som utvidet kode 1811 (trigger), som alle triggere deler. `SqliteConstraintErrors.IsForeignKeyViolation` godtar derfor 1811 bare når meldingen også nevner «FOREIGN KEY». En egendefinert trigger med `RAISE(ABORT, ...)` gir dermed ikke feilaktig «i bruk»-feil (testet).
- **Tid og dato:** `CreatedAt`, `UpdatedAt` og `CompletedAt` lagres som UTC-tekst og leses tilbake med `DateTimeKind.Utc` (`UtcDateTimeConverter`, også for `CompletedAt` som kan være `null`). `DueDate` lagres som ren dato (`yyyy-MM-dd`). Enumer lagres som lesbar tekst. `CompletedAt` er `null` for uferdige oppgaver, og gjenåpning nullstiller den også etter omstart.
- **Forfalt lagres ikke.** Det beregnes i `TaskItemService` mot norsk dato (`NorwegianTime`), aldri i SQLite.
- **Migrering:** kun ny tabell, to fremmednøkler og to indekser; eksisterende migreringer er uendret. Testet fra skjemaet etter M2E (`AddBoardCaseDecisionDate`) med data, og fra tom database (`TaskItemMigrationTests`).
- Dashboard (M4) og sikkerhetskopi (M5) kom senere.

## Elbillading: domenemodell (M4E-A)

Domenelaget og testene ble laget i M4E-A. Lagringen (database, migrering, repositories og atomiske transaksjoner) kom i M4E-B, beskrevet i neste avsnitt. Brukergrensesnittet (M4E-C) er beskrevet i avsnittet «Elbillading: brukergrensesnitt (M4E-C)». Demodata for ladeanlegget kom i M4E-D (se «Demodata»); før det sto laderne bare som merknader på boenhetene.

**Det fysiske anlegget:** én felles hovedmåler og undermålere («minusmålere») fordelt på sikringsskap, én til hver boenhets elbillader. Antallet er ikke fast (se [M2c](#m2c-fleksibelt-antall-undermålere)); versjon 1 hadde åtte, fire i hvert av to skap. Undermålerne er ikke innebygd i ladeboksene. Alle målerstander registreres for hånd. Ingen fjernstyring, API-integrasjon eller automatisk avlesning.

```mermaid
graph TD
    Facility["ChargingFacility<br/>(ett ladeanlegg)"] --> Main["Meter: Main<br/>(hovedmåler, ingen lader)"]
    Facility --> Charger["EvCharger (8)<br/>én per boenhet"]
    Charger --> Sub["Meter: Sub (8)<br/>CabinetNumber 1 eller 2"]
    Unit["HousingUnit"] --- Charger
    Main --> Readings["MeterReading<br/>ReadAt, Kwh, RegisteredAt"]
    Sub --> Readings
```

- **Klasser (Domain):** `ChargingFacility`, `EvCharger` (boenhet, nummer, produsent, modell, `ChargerStatus`, har husstanden elbil, merknader), `Meter` (`MeterKind` Main/Sub, `EvChargerId` for undermåler, `CabinetNumber` 1 eller 2) og `MeterReading` (`ReadAt` i UTC, `Kwh` som `decimal` med inntil seks desimaler, `RegisteredAt`, `UpdatedAt`, `DeletedAt`, merknader) samt `MeterReadingRevision` (historikken). Målere og avlesninger har en `PublicId` som aldri endres. Repository-grensesnittene står i `ChargingRepositories.cs`. `ChargingService` samler oppsett, registrering og korrigering, og `MeterRegisterService` (M2b) de fysiske målerne.
- **Status er adskilt fra boenheten og fra målerne.** `ChargerStatus` (I bruk, Ikke i bruk, Midlertidig deaktivert) er administrativ. Den hindrer verken avlesning eller registrering av undermåleren, og laderen beholder måleren og all historikk. En inaktiv boenhet påvirker ikke laderen.
- **Én lader per boenhet:** kontrolleres i tjenesten (`EvChargerAlreadyExistsException`); databasen får en unik begrensning i M4E-B. Registrering av en lader oppretter også undermåleren.
- **Felles målerlogikk:** `MeterHistory` har reglene og beregningene for alle målere, uavhengig av om det er hoved- eller undermåler.

### Regler (forslag, lagt inn i koden og testene)

| Tema | Regel |
|---|---|
| Målerstand | Akkumulert verdi i kWh, 0–9 999 999,999999, maks seks desimaler (flere avvises, ikke rundes; sluttnuller teller ikke). Aldri negativ. Målerstander summeres aldri som forbruk. |
| Første avlesning | Startverdi uten forbruk. |
| Forbruk | Forbruk = målerstand − forrige avlesning av samme måler i tid. Beregnes alltid, lagres aldri. Samme verdi som forrige gir 0 kWh (reelt nullforbruk). |
| Kronologi | En avlesning kan ikke være lavere enn en tidligere eller høyere enn en senere avlesning av samme måler (`MeterReadingSequenceException`, som oppgir naboavlesningen). Etterregistrering mellom to avlesninger er tillatt hvis verdien passer. |
| Sammenfallende tidspunkt | To avlesninger av samme måler kan ikke ha nøyaktig samme tidspunkt (dato og klokkeslett). Samme dag med ulikt klokkeslett er greit. Ulike målere kan ha samme tidspunkt. Tidspunktet kan ikke ligge frem i tid. |
| Registrering av alle målere samlet | `RegisterReadingSetAsync`: ett felles tidspunkt, hovedmåler først og så undermålerne. Settet lagres ikke som egen post; avlesningene deler bare `ReadAt`. |
| Delvis utfylt | Tomt felt betyr «ikke avlest», aldri null kWh. Null må skrives som 0. Minst én verdi kreves. Alt kontrolleres først; er én verdi ugyldig, lagres ingenting. Et sett kan fullføres senere ved å registrere de manglende målerne med samme tidspunkt. |
| Korrigering | `CorrectReadingAsync` endrer dato, verdi og merknad etter de samme reglene som ved registrering (uten selve avlesningen som sammenligningsgrunnlag). Ved feil endres ingenting. `RegisteredAt` beholdes, `UpdatedAt` settes. Begrunnelse er obligatorisk, og verdiene fra før lagres. Endres ingenting, lagres heller ingen historikk. |
| Sletting og gjenoppretting | `DeleteReadingAsync` markerer avlesningen som slettet (`DeletedAt`) med begrunnelse; den teller da ikke i kronologi, forbruk eller avstemming. `RestoreReadingAsync` tar den tilbake etter ny kronologikontroll. Ingen metode fjerner en avlesning. |
| Avstemming | Differanse = hovedmålerforbruk − sum undermålerforbruk. Prosent = differanse / hovedmålerforbruk × 100 når hovedmålerforbruket ikke er 0. Positiv differanse betyr at hovedmåleren målte mer enn undermålerne, negativ at undermålerne tilsammen viser mer. |
| Sammenlignbar periode | Hver måler bruker avlesningen nærmest start og slutt av perioden, men høyst 24 timer unna (`MeterHistory.DefaultTolerance`). Ved lik avstand velges den tidligste. Perioden er normalt mellom to hovedmåleravlesninger (`ChargingReconciler.MainMeterPeriods`). |
| Ufullstendig | Mangler hovedmåleren eller en undermåler avlesning nær start eller slutt (eller har ingen avlesninger), er avstemmingen ufullstendig. Da finnes ingen differanse eller prosent, og de manglende målerne listes med årsak (`MissingStart`, `MissingEnd`, `MissingBoth`, `NoReadings`, `SameReading`). Manglende forbruk estimeres aldri, og en deaktivert lader antas ikke å ha brukt null. |

### Beslutninger (M4E-A)

| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Ett `Meter`-objekt for både hoved- og undermåler | Egne klasser | Felles regler og beregninger i `MeterHistory`; ingen duplisering. |
| Avlesningstidspunkt som UTC `DateTime` (dato og klokkeslett) | Bare dato | Kravet er dato og klokkeslett, og to avlesninger på samme dag kan være ulike. Brukeren skriver norsk tid som konverteres i brukergrensesnittet (M4E-C). |
| Sikringsskap som `CabinetNumber` (heltall 1–99, fra M2c) på undermåleren | Eget skapregister | Enkelt, og dekker behovet uten fast antall skap. |
| Avlesningssett lagres ikke som egen post | `ReadingSet`-tabell | Enklere skjema og database; sett kan fullføres og korrigeres per avlesning. |
| Toleranse på 24 timer for «samme tidspunkt» | Krav om identisk tidspunkt | Håndavlesninger skjer sjelden på minuttet. Toleransen kan endres ved kall. |
| Ingen proratering av forbruk på kalenderdager | Fordele forbruk | Ville gitt anslag som ser ut som målinger. Eventuelt senere som eksplisitt valg. |

**Senere endret:** fysiske målere, målerbytte og tidsavgrensede koblinger til andre kilder kom i M2b, se [Fysiske målere og målerbytte](#fysiske-målere-og-målerbytte-m2b). En senere integrasjon kan registrere avlesninger gjennom `RegisterReadingAsync` med de samme reglene.

## Elbillading: lagring (M4E-B)

Domenemodellen fra M4E-A er lagret med EF Core 10 og SQLite. M4E-B omfattet verken brukergrensesnitt eller demodata; de kom i M4E-C og M4E-D og er implementert.

### Tabellene

```mermaid
erDiagram
    HousingUnits ||--o| EvChargers : "én lader per boenhet (unik)"
    ChargingFacilities ||--o{ EvChargers : "anlegg"
    ChargingFacilities ||--o{ Meters : "anlegg"
    EvChargers ||--o{ Meters : "én undermåler i drift per lader"
    Meters ||--o{ MeterReadings : "avlesninger"
    Meters ||--o{ MeterReplacements : "gammel og ny måler"
    Meters ||--o{ MeterExternalIds : "koblinger med periode"
    MeterReadings ||--o{ MeterReadingRevisions : "historikk"
```

| Tabell | Viktige kolonner | Håndheves av databasen |
|---|---|---|
| `ChargingFacilities` | `Id`, `Name`, `Notes`, `CreatedAt` | `CHECK (Id = 1)`: bare ett anlegg (autoinkrement starter på 1 og gjenbruker ikke Id-er, så et andre anlegg ville fått Id 2 og avvises) |
| `EvChargers` | `ChargingFacilityId`, `HousingUnitId`, `ChargerNumber`, `Manufacturer`, `Model`, `Status` (tekst), `HasElectricVehicle` (nullbar), `Notes`, `CreatedAt`, `UpdatedAt` | Unik indeks på `HousingUnitId` (én lader per boenhet) |
| `Meters` | `ChargingFacilityId`, `Kind` (`Main`/`Sub`, tekst), `EvChargerId` (null for hovedmåler), `CabinetNumber`, `Name`, `Notes`, `CreatedAt`, `PublicId`, `SerialNumber`, `InstalledAt`, `RetiredAt` | Unik indeks på `PublicId`. Unik delvis indeks på `EvChargerId` `WHERE RetiredAt IS NULL` (én undermåler i drift per lader; flere NULL er tillatt i SQLite, så hovedmåleren påvirkes ikke). Unik delvis indeks på `ChargingFacilityId` `WHERE Kind = 'Main' AND RetiredAt IS NULL` (én hovedmåler i drift). Unikt serienummer blant målere i drift. `CHECK`: hovedmåler har ingen lader og intet skap, undermåler har lader og skap 1 eller 2 |
| `MeterReadings` | `MeterId`, `ReadAt` (UTC), `Kwh` (tekst, se under), `RegisteredAt`, `UpdatedAt`, `Notes`, `PublicId`, `DeletedAt` | Unik indeks på `PublicId`. Unik delvis indeks på (`MeterId`, `ReadAt`) `WHERE DeletedAt IS NULL`: ingen duplikater blant avlesningene som gjelder. `CHECK (CAST(Kwh AS REAL) >= 0)` |
| `MeterReadingRevisions` | `ReadingId`, `ReadingPublicId`, `MeterId`, `RevisionNumber`, `ChangeKind` (tekst), `ReadAt`, `Kwh`, `Notes` (verdiene **før** endringen), `ChangedAt`, `Reason` | Unik indeks på (`ReadingId`, `RevisionNumber`). Fremmednøkler til avlesning og måler uten cascade |

| `MeterReplacements` | `OldMeterId`, `NewMeterId`, `ReplacedAt`, `Reason`, `RegisteredAt`, `EndReadingId`, `StartReadingId`, `AnnulledAt`, `AnnulReason` | En måler tas ut av høyst ett bytte som ikke er annullert, og settes inn av høyst ett. Fremmednøkler uten cascade |
| `MeterExternalIds` | `Source`, `ExternalId`, `MeterId`, `ValidFrom`, `ValidTo`, `LinkedAt`, `RemovedAt`, `RemovalReason` | Unik indeks på (`Source`, `ExternalId`, `ValidFrom`) `WHERE RemovedAt IS NULL`. At perioder ikke overlapper, kontrolleres i domenet i lagringstransaksjonen |

Alle fremmednøkler er `DeleteBehavior.Restrict`, uten cascade. Det betyr at en boenhet med lader, en lader med måler, en måler med avlesninger og et anlegg med innhold ikke kan slettes. Å slette en boenhet som har en lader gir den samme `HousingUnitInUseException` som for styresaker og oppgaver, fordi `EfHousingUnitRepository` oversetter alle fremmednøkkelbrudd. En avlesning med historikk kan ikke fjernes fra databasen, og programmet sletter avlesninger bare logisk.

Under utviklingen avdekket testen `Database_RefusesMetersThatBreakTheKindCabinetAndChargerRules` en hullet regel: `"CabinetNumber" IN (1, 2)` er ikke usant for `NULL` i SQL, så en undermåler uten skapnummer slapp gjennom. Kontrollen har derfor også `"CabinetNumber" IS NOT NULL`. Migreringen var ikke committet da, så den ble laget på nytt i stedet for å lage en ekstra rettelsesmigrering.

### Desimaler uten presisjonstap
SQLite har ingen eksakt desimaltype (bare heltall, flyttall, tekst og blob). EF Core-leverandøren for SQLite lagrer derfor `decimal` som **TEXT** med den eksakte verdien, for eksempel `'1234.567'`. Null skrives `'0.0'`, og tall med færre desimaler får ikke tilføyd nuller (`'10.5'`). Det er derfor ingen avrunding eller flyttallsfeil (`0.1 + 0.2` blir ikke `0.30000000000000004`). Domenet tillater høyst seks desimaler, og testene leser tilbake blant annet `0.000001`, `1234.567891` og `9999999.999999`, samt `0`, `0.001`, `0.125`, `10.5`, `1234.567` og `9999999.999` uten tap, og kontrollerer at kolonnen har typen `text`.

Begrensning: siden verdiene er tekst, kan SQLite ikke sortere eller summere dem riktig. Det gjør vi heller ikke i databasen: forbruk beregnes i C# (`MeterHistory`) av verdier som er hentet ut. `CHECK`-kontrollen mot negative verdier bruker `CAST(... AS REAL)`, som er nøyaktig nok til å skille negative fra ikke-negative.

### Korreksjonshistorikk og logisk sletting (M2a)

Hver korreksjon, sletting og gjenoppretting lager en `MeterReadingRevision` med verdiene slik de var før. `IMeterReadingRepository.SaveChangeAsync(reading, revision)` lagrer avlesningen og revisjonen med ett `SaveChangesAsync`, altså i én transaksjon. **Samtidige endringer** (for eksempel to faner). Kontrollene i tjenesten skjer før lagringen, så repositoryet gjentar dem i lagringstransaksjonen, som tar SQLites skrivelås når den starter:

| Kontroll | Feil |
|---|---|
| den lagrede avlesningen er fortsatt slik revisjonen sier den var før endringen | `MeterReadingChangedException` |
| ny, korrigert eller gjenopprettet avlesning passer fortsatt i kronologien | `MeterReadingSequenceException` eller opptatt tidspunkt |
| to revisjoner med samme nummer (unik indeks) | `MeterReadingChangedException` |

Skjemaet og dialogene sender dessuten med verdiene brukeren så (`seen`). Er avlesningen endret siden, avvises valget, slik at ingen overskriver eller sletter noe de ikke har sett.

| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Revisjonen lagrer verdiene **før** endringen | Verdiene etter | Den gjeldende verdien står allerede på avlesningen; originalen finnes i revisjon 1. |
| Gjenoppretting er en egen revisjon (`Restored`) | Fjerne slettemarkeringen uten spor | Hele forløpet skal kunne etterprøves. |
| Revisjonen viser til avlesningen med `ReadingId`, og har `PublicId` som kopi | Fremmednøkkel på `PublicId` | Det siste ville krevd at tabellen med avlesninger ble bygget om. |
| Begrunnelse kreves også ved korreksjon | Bare ved sletting | En endret målerstand uten forklaring kan ikke kontrolleres senere. |
| Ingen triggere i databasen | Triggere som nekter endring og sletting | Programmet har ingen metode som gjør det. Direkte SQL i filen er ikke vernet. |

I brukergrensesnittet beholdes sekundene når tidsfeltet fortsatt viser det opprinnelige minuttet (`ChargingInput.TryConvertCorrectedTime`). Antall desimaler kontrolleres på teksten før den tolkes, fordi `decimal.Parse` ellers runder svært lange tall.

Migreringen `AddMeterReadingHistory` legger til kolonnene og tabellen, gir hver eksisterende måler og avlesning en tilfeldig GUID og lager tidsindeksen på nytt som delvis indeks. Ingen tabell bygges om. `DatabaseUpgrader` tar kopi av databasen før den kjøres.

### Fysiske målere og målerbytte (M2b)

En **plass** er hovedmåleren eller undermåleren til en lader. En **fysisk måler** er apparatet som står der i en periode. Hver fysisk måler er én rad i `Meters` med egen `PublicId`, serienummer, `InstalledAt` og `RetiredAt`. Målerne fra før beholder raden og ID-en sin; serienummer og installasjonstidspunkt er tomme, altså **ukjent**, til noen registrerer dem.

```mermaid
graph LR
    Charger["EvCharger (plassen)"] --> Old["Meter A<br/>tatt ut"]
    Charger --> New["Meter B<br/>i drift"]
    Replacement["MeterReplacement<br/>tidspunkt, begrunnelse"] --> Old
    Replacement --> New
    Replacement --> End["sluttavlesning på A"]
    Replacement --> Start["startavlesning på B"]
```

**Målerbytte.** `MeterRegisterService.ReplaceMeterAsync` tar imot ett tidspunkt, sluttavlesning på den gamle, startavlesning på den nye, eventuelt serienummer og en obligatorisk begrunnelse. En verdi kan mangle, men da må det krysses av for at måleren ikke ble avlest. Ingen avlesning flyttes: de gamle blir på den gamle måleren, med historikken sin. Verdien som mangler, kan registreres senere med byttetidspunktet. Byttetidspunktet på de to avlesningene kan ikke endres; verdi og merknad kan korrigeres på vanlig måte.

**Avstemming.** Forbruket regnes for hver fysiske måler for seg og summeres per plass: gammel (slutt − start) + ny (slutt − start). To målerstander fra ulike målere trekkes aldri fra hverandre. På selve byttetidspunktet teller bare en avlesning med nøyaktig det tidspunktet, ikke 24-timers toleransen. Mangler en verdi, er plassen og avstemmingen ufullstendig. Hver plass teller som én, uansett hvor mange målere den har hatt. En lader som ikke er i bruk, har fortsatt en måler som avleses, og forbruket den viser, tas med.

**Feil bytte** annulleres med begrunnelse, så lenge den nye måleren ikke har andre aktive avlesninger enn startavlesningen fra byttet og ikke selv er byttet. Den nye måleren merkes annullert (aldri i drift), den gamle settes i drift igjen, og koblingene føres tilbake. Bare de to avlesningene byttet peker på (`EndReadingId` og `StartReadingId`), slettes logisk med revisjon. Tidspunktet sier ikke hvilke avlesninger byttet laget, siden andre kan registreres på samme tidspunkt.

| Situasjon | Ved annullering |
|---|---|
| Avlesning på den gamle måleren registrert for seg, også på byttetidspunktet | beholdes uendret |
| Annen avlesning på den nye måleren, også på byttetidspunktet | annulleringen avvises; brukeren må selv slette den med begrunnelse, og den kan da ikke gjenopprettes etter annulleringen |
| Slutt- eller startavlesningen er korrigert | slettes; alle tidligere verdier står i revisjonene |
| Slutt- eller startavlesningen er allerede slettet | ingen ny endring |

**Koblinger til andre kilder** (`MeterExternalIds`) har halvåpne perioder `[ValidFrom, ValidTo)`. Samme eksterne ID kan ikke peke på to målere samtidig, og en måler har høyst én kobling per kilde i en periode. Ved bytte avsluttes koblingen på den gamle, og en ny starter på den nye. En feil kobling fjernes logisk med begrunnelse. Ingen side oppretter koblinger ennå; det kommer med importen (M5).

**Atomisk lagring.** `IMeterRegisterRepository` tar imot en funksjon fra domenet. Repositoryet starter en transaksjon (SQLites skrivelås tas ved starten), leser registeret **inne i den**, lar `MeterRegisterRules` planlegge endringen mot de ferske radene, og lagrer alt eller ingenting. Dermed kan ikke to faner bytte samme måler, og en feil midt i lagringen etterlater ingenting. Vanlige registreringer kontrollerer på samme måte at måleren var i drift på avlesningstidspunktet.

| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Én rad per fysisk måler i `Meters` | Egen tabell for plasser og en for apparater | Avlesninger og `PublicId` fra M2a blir stående urørt, og ingen tabell må bygges om. Plassen kan leses av lader og målertype. |
| Egen tabell for bytter, som peker på avlesningene | Bare datoer på målerne | Begrunnelsen og hvilke avlesninger som hører til byttet, kan etterprøves, og et feil bytte kan annulleres presist. |
| Domenet planlegger, repositoryet gir transaksjonen | Reglene i repositoryet, eller en generell Unit of Work | Reglene kan testes uten database, og de kjøres likevel mot ferske data. |
| Ett felles tidspunkt for slutt og start | Egne tidspunkter | Enkelt å forstå, og det blir ikke et ukjent mellomrom mellom målerne. |
| Manglende verdi tillates, men må krysses av | Kreve begge | Et utført bytte må kunne registreres. Perioden vises som ufullstendig. |
| Annullering | Redigere eller slette byttet | Alt som skjedde, bevares. |

Migreringen `AddPhysicalMeters` legger til tre kolonner og to tabeller, og lager de to unike målerindeksene på nytt som delvise. Ingen eksisterende verdi endres, og ingen tidspunkter lages. `DatabaseUpgrader` tar kopi av databasen før den kjøres.

### Atomisk lagring
Kravet var at en feil aldri skal etterlate halve data. Løsningen er liten og spesifikk i stedet for en generell Unit of Work:

| Operasjon | Hvordan |
|---|---|
| Avlesningssett for opptil ni målere | `IMeterReadingRepository.AddRangeAsync(readings)`: alle avlesningene settes inn i **én eksplisitt databasetransaksjon** (`BeginTransactionAsync`, `SaveChangesAsync`, `CommitAsync`). `ChargingService.RegisterReadingSetAsync` validerer alt først (som i M4E-A), og lagrer så med ett kall. |
| Lader og undermåler | `IEvChargerRepository.AddWithSubMeterAsync(charger, createSubMeter)`: laderen lagres, Id-en brukes til å lage undermåleren, og begge committes sammen. |
| Anlegg og hovedmåler | `IChargingFacilityRepository.AddWithMainMeterAsync(facility, createMainMeter)`: samme mønster. |

Hvorfor en `Func<int, Meter>` i kontrakten? Undermåleren trenger laderens Id, som databasen deler ut ved lagring. Funksjonen lar repositoryet gi Id-en videre uten at tjenesten må lagre først og så lagre igjen (to trinn kan feile hver for seg). Alternativene var en generell Unit of Work eller transaksjoner i tjenesten, som ville krevd at Domain kjente til databasetransaksjoner.

**Dette er en endring i domenekontraktene fra M4E-A, med en konkret grunn:** `IEvChargerRepository.AddAsync` og `IChargingFacilityRepository.AddAsync` er erstattet av `AddWithSubMeterAsync` og `AddWithMainMeterAsync` (en lader eller et anlegg skal aldri finnes uten måler), og `IMeterReadingRepository` fikk `AddRangeAsync`. Den tidligere «rydd opp etterpå»-koden i `ChargingService` (som slettet allerede lagrede avlesninger ved feil) er fjernet, siden databasen nå ruller tilbake.

Unntak fra databasen oversettes i repositoryene: unik indeks på `EvChargers.HousingUnitId` gir `EvChargerAlreadyExistsException`, `CHECK` på anleggstabellen gir `ChargingFacilityAlreadyExistsException`, og en duplisert (måler, tidspunkt) gir `ArgumentException` med `ParamName = "ReadAt"`, samme feil som tjenesten gir når den oppdager duplikatet først. `SqliteConstraintErrors` fikk `IsUniqueViolation` (koder 2067/1555 og indeksnavn i meldingen) og `IsCheckViolation` (kode 275 og navn).

### Avstemming og «tilnærmet» (liten endring i Domain)
`MeterConsumption` fikk `IsApproximate`, og `ChargingReconciliation` fikk `HasApproximateReadings`. En avlesning regnes som tilnærmet når den ikke er nøyaktig på periodens start eller slutt (den ble funnet innenfor 24-timers toleransen). Tallene gjelder da intervallet mellom avlesningene, ikke nøyaktig perioden. Avstemmingen er fortsatt fullstendig hvis alle målere har avlesninger innenfor toleransen. Ingenting estimeres, og manglende avlesning er aldri null. Ved målerbytte gjelder reglene i [neste avsnitt om fysiske målere](#fysiske-målere-og-målerbytte-m2b).

### Migrering
`AddChargingFacility` (20261120…) oppretter bare de fire tabellene og indeksene. Ingen eksisterende tabeller berøres, og ingen data opprettes. Den fungerer på en tom database og på en database med boenheter, styresaker og oppgaver (testet i `ChargingMigrationTests`).

### Oppstart og DI
`AddSameieHubInfrastructure` registrerer de fire repositoryene (scoped), og `Program.cs` registrerer `ChargingService` (scoped). Vanlig oppstart oppretter ingen anlegg, ladere eller målere: tabellene er tomme, og det er testet. Oppstarten ble også kontrollert manuelt mot en isolert database. Brukerens ordinære database ble ikke brukt.

## Demodata (M4D, utvidet i M4E-D)

`Infrastructure/Demo/DemoDatabaseSeeder` oppretter det fiktive Fiktivdalen Sameie (8 boenheter, 12 styresaker, 20 oppgaver og et ladeanlegg). `DemoChargingPlan` inneholder det faste ladeinnholdet (ladere, skap, status, startverdier, forbruk per periode og rundenes tidspunkt). Seederen oppretter ladedata fra planen, og fullstendighetskontrollen sammenligner databasen med den samme planen, så de to ikke kan komme i utakt. Innholdet og kommandoene er beskrevet i [DEMO.md](DEMO.md).

- **Eksplisitt kommando:** `dotnet run --project src/SameieHub.Web -- --seed-demo` (skriptet `scripts/demo.ps1` setter `Database__Path`). Seederen kjøres aldri ved vanlig oppstart. `Program.cs` avviser kommandoen (og den skrivebeskyttede `--check-demo`) før noe opprettes med mindre den normaliserte, absolutte stien er nøyaktig `DemoDatabaseLocation.GetPath()` (`%LOCALAPPDATA%\SameieHubDemo\sameiehub-demo.db`), se `IsDemoDatabasePath`. Valg av database ved vanlig oppstart er uendret.
- **Ekte tjenester:** seederen bruker `HousingUnitService`, `BoardCaseService`, `TaskItemService` og `ChargingService` med repositories og migreringer, ingen SQL. En liten privat `DemoClock` flytter tiden bakover mens dataene opprettes, slik at registrerings- og fullføringstidspunkt blir spredt over månedene før i dag uten å gå forbi nåtid. Frister, møtedatoer og avlesninger regnes fra dagens norske dato (avlesningene kl. 08:00 norsk tid, konvertert til UTC). Kronologireglene til `ChargingService` gjelder også for demodataene.
- **`InspectAsync` og fem tilstander (`DemoDatabaseState`):** tom, komplett, eldre demo uten ladedata, delvis opprettet og andre data. `SeedAsync` bruker tilstanden: tom gir opprettelse, komplett gjør ingenting, og de tre andre gir `DemoDatabaseOutdatedException`, `DemoDatabaseIncompleteException` eller `DemoDatabaseNotEmptyException`. Ingen av feilene endrer databasen. `--check-demo` bruker bare `InspectAsync`.
- **Komplett betyr riktig innhold:** boenhetene, den siste styresaken og oppgaven, anleggets navn, én lader per boenhet med riktig nummer og sikringsskap, og at hver målers planlagte målerstander er de første avlesningene. Avlesninger registrert senere påvirker ikke kontrollen; slettede eller korrigerte demoavlesninger gjør det. En separat versjonsmarkør ble vurdert og ikke valgt (se [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md)).
- **Feil under opprettelse:** `CreateDemoDataSafelyAsync` fjerner boenheter, styresaker og oppgaver hvis noe feiler før ladedata (databasen var tom fra start). Ladere, målere og avlesninger kan ikke slettes gjennom repositoryene, med vilje. Feiler opprettelsen av ladedata, kastes `DemoDatabaseIncompleteException` med den opprinnelige feilen som indre unntak, og neste kjøring sier at demoen må nullstilles. Nullstilling sletter hele demofilen, så ingen fremmednøkler må ryddes.
- **Hvorfor i Infrastructure og i `Program.cs`:** ingen nye prosjekter eller pakker; seederen trenger bare repository-grensesnittene.
- **Carport** er tekst i `HousingUnit.Notes`. Laderne er egne entiteter, og merknadene nevner dem ikke lenger, så informasjonen ikke blir motstridende.

### Oppstart med dobbeltklikk (M4E-D)
`scripts/Start-demo.cmd` kjører `demo.ps1 launch` med `-NoProfile -ExecutionPolicy Bypass` for denne prosessen. `launch` sjekker `dotnet` og port 5100, oppretter demoen om filen mangler, sjekker en eksisterende demo (`--check-demo`) og starter appen som en barneprosess. Den åpner nettleseren først når `http://localhost:5100` svarer med 200, rapporterer oppstartsfeil og stopper hele prosesstreet (`taskkill /T`) når vinduet lukkes. `Nullstill-demo.cmd` spør og kjører `demo.ps1 reset`. Ingen permanent konfigurasjon endres, og den ordinære databasen brukes ikke.

## Dashboard (M4)

> Slik siden ble laget i M4. Den er redesignet i M5D og heter nå «Oversikt»: tre tall (forfalte oppgaver, åpne oppgaver, åpne styresaker), «Må følges opp» (inntil 5), «Kommende saker med møtedato» (inntil 5), en seksjon for elbillading, menyen «+ Ny», og «Kom i gang» når ingenting er registrert. Den har ikke lenger listen «Kommende datoer» eller knappen «Oppdater oversikten», selv om `DashboardOverview` fortsatt beregner mer enn siden viser.

`Pages/Dashboard.razor` (rute `/`) leser fra de eksisterende tjenestene `HousingUnitService`, `BoardCaseService` og `TaskItemService`, og gir dataene til den rene klassen `DashboardOverview` i Domain. Det finnes ingen `DashboardService`, ingen nytt repository og ingen lagrede tall. Dashboardet endrer aldri data.

```mermaid
graph LR
    Page["Dashboard.razor"] --> Units["HousingUnitService"]
    Page --> Cases["BoardCaseService"]
    Page --> Tasks["TaskItemService<br/>(GetToday)"]
    Page --> Overview["DashboardOverview.Create<br/>(Domain, ren funksjon)"]
```

- **Hvorfor en hjelpeklasse:** `DashboardOverview.Create(boenheter, styresaker, oppgaver, i dag)` har ingen avhengigheter, så alle regler testes uten Blazor og uten klokke. «I dag» er norsk dato fra `TaskItemService.GetToday()`; siden leser den ved hver lasting.
- **Tall:** aktive boenheter = `IsActive`; åpne styresaker = status ikke `Closed`; åpne oppgaver = status ikke `Completed`; forfalte oppgaver = åpne oppgaver der `TaskItem.IsOverdue(i dag)`. Fullførte oppgaver teller aldri som åpne eller forfalte.
- **Oppfølging:** åpne oppgaver med frist senest `i dag + 7 dager` (altså forfalte, frist i dag og nær frist), sortert på frist (eldst først), så høyest prioritet, så laveste Id; maks 8. Oppgaver uten frist tas ikke med.
- **Styresaker:** åpne saker, sist oppdaterte først (`UpdatedAt`), maks 5.
- **Kommende datoer:** møtedatoer på åpne saker fra i dag og 60 dager frem, og oppgavefrister fra dag 8 til dag 60 (de nærmere fristene ligger i oppfølgingslisten, så de gjentas ikke). Sortert på dato; ved lik dato kommer styremøte før frist; maks 8.
- **Feil:** leses ikke alle tre kildene, vises en feilmelding og «Prøv igjen», ikke nuller. Feil logges uten tekst fra dataene.
- **Lenken «Forfalte oppgaver»:** `TaskList` leser `?forfalt=1` og starter med «Bare forfalte» avkrysset.

### Beslutninger (M4)

| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Ren `DashboardOverview` i Domain | `DashboardService` med repositories | Ingen ny avhengighet eller lag; reglene kan testes direkte. |
| Oppfølgingsvindu på 7 dager | Alle åpne oppgaver med frist | Listen skal vise det som haster; resten finnes i «Kommende datoer» og oppgavelisten. |
| Frister etter dag 7 i «Kommende datoer» | Gjenta oppgavene fra oppfølgingslisten | Unngår duplisering uten at noen frister faller utenfor. Et styremøte vises både i styresaklisten (møtedato-kolonnen) og i «Kommende datoer», fordi det gir en samlet datooversikt. |
| «Åpne styresaker» lenker til hele listen | Filtrert visning | Styresaklisten har ikke filter «åpne»; å bygge det bare for dashboardet ville vært uforholdsmessig. |
| Manuell «Oppdater oversikten» | Timer eller sanntid | Enkelt og forutsigbart for ett lokalt program. |

## Oppgaver i brukergrensesnittet (M3D)

> Listen og detaljsiden er redesignet i M5D (hurtigvalgene «Åpne», «Forfalte» og «Fullførte», «Angre» etter statusendring, og kort på smal skjerm i stedet for en skjult handlingskolonne).

Filene ligger i `Web/Components/Pages/TaskItems/` etter samme mønster som styresaker: `TaskList` (`/oppgaver`), `TaskCreate`, `TaskEdit`, `TaskForm` (felles skjema) med `TaskFormModel`, `TaskDetail`, `TaskText` (norske navn og CSS-klasser), `TaskFieldMessages` (feilmeldinger per felt), `TaskStatusBadge`, `TaskPriorityBadge` og `TaskDueDate` (frist med «Forfalt»/«Frist i dag»). Den gamle plassholderen er fjernet.

```mermaid
graph LR
    List["TaskList"] --> Filter["TaskItemFilter / TaskItemSorting<br/>(Domain)"]
    List --> Service["TaskItemService<br/>(Domain)"]
    Create["TaskCreate"] --> Form["TaskForm"]
    Edit["TaskEdit"] --> Form
    Form --> Service
    Detail["TaskDetail"] --> Service
    BoardCaseDetail["BoardCaseDetail"] -.viser oppgaver.-> Service
    HousingUnitDetail["HousingUnitDetail"] -.viser oppgaver.-> Service
```

- **Filter og sortering i Domain:** `TaskItemFilter.Apply` og `TaskItemSorting.Sort` er rene funksjoner uten UI og database (samme mønster som `BoardCaseFilter`), og er enhetstestet uten Blazor. `TaskItemFilterCriteria.OverdueOn` tar dagens norske dato som parameter, så testene kontrollerer midnattsgrensen uten klokke. `OpenOnly` skjuler fullførte oppgaver, men ignoreres når en bestemt status er valgt.
- **Forfall:** siden henter «i dag» fra `TaskItemService.GetToday()` ved hver visning og bruker `TaskItem.IsOverdue`. Ingenting lagres.
- **Status:** alle statusendringer går via `TaskItemService.ChangeStatusAsync`. «Marker som fullført» og «Gjenåpne» er bare knapper som kaller den med en bestemt status, så forretningslogikken finnes ett sted. Gjenåpning gir «Pågår».
- **Forhåndsvalg fra URL:** `TaskCreate` leser `boenhet` og `styresak` som tekst og tolker dem med `int.TryParse`; verdien godtas bare hvis boenheten er aktiv eller styresaken finnes. Ellers vises en melding, og ingenting forhåndsvelges. Skjemaet sender `TaskItemDetails` til tjenesten, som uansett kontrollerer koblingene på nytt.
- **Feil:** databasefeil logges uten skjemaverdier eller fritekst og vises som en generell melding. Testene sjekker at tittel og merknader ikke havner i loggen.
- **Oppgaveseksjon på andre sider:** `BoardCaseDetail` og `HousingUnitDetail` injiserer `TaskItemService` og viser oppgavene sine (sortert etter frist). Det gjør at begge sidene også feiler hvis oppgaver ikke kan leses, på samme måte som styresakslisten på boenhetssiden.

### Beslutninger (M3D)

| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Standard viser ikke fullførte oppgaver, med «Alle» og «Fullførte» i samme statusvalg | Egen avkrysning for fullførte | Ett valg er enklere og følger kravet; samme filtermønster som styresaker. |
| Standardsortering på frist, uten frist og fullførte sist | Nyeste først (som styresaker) | Forfalte oppgaver må være lette å finne uten ekstra klikk. |
| Gjenåpning gir «Pågår» | «Ikke startet» | Samme valg som for styresaker; en oppgave som har vært fullført har vært i arbeid. Brukeren kan velge annen status. |
| Handlingskolonnen skjules på smal skjerm | Vannrett rulling i tabellen | Målt i nettleser: ellers fikk siden vannrett rulling ved 375 px. Tittelen er lenke til detaljsiden. |
| Søk dekker ikke merknader | Søk i alle tekstfelt | Merknader kan inneholde sensitive opplysninger og er ikke nødvendige for å finne en oppgave. |

### Beslutninger (M3B)
| Beslutning | Alternativer | Begrunnelse |
|---|---|---|
| `GetToday()` og `GetOverdueAsync()` i tjenesten | egen dashboardtjeneste; kolonne i databasen | Minst mulig kode; filtrering i minnet; ingen skjult systemklokke. |
| `NorwegianTime` i Domain | la tjenesten bruke `TimeProvider.GetLocalNow()` | `GetLocalNow()` følger PC-ens tidssone; norsk dato skal gjelde uansett. |
| Referansekontroll i tjenesten, bare for endrede koblinger | kontroll av alle koblinger hver gang | En senere deaktivert boenhet skal ikke blokkere redigering. |
| Styresak kan være i alle statuser | bare åpne saker | Oppgaver kan følge opp et vedtak også etter at saken er avsluttet. |
| Hjelpemetodene for referansekontroll er skrevet i `TaskItemService` | felles hjelper med `BoardCaseService` | To små metoder; en felles hjelper ville gitt endringer i M2. |

## Elbillading: brukergrensesnitt (M4E-C)

> Sidene er redesignet i M5D med faner, statuslinjer og ladere gruppert etter sikringsskap.

Sidene ligger i `Web/Components/Pages/Charging/`. Razor-sidene bruker bare `ChargingService`, `HousingUnitService` og `ChargingOverview`/`ChargingReconciler` fra Domain; ingen side kaller et repository direkte.

**Domeneendring før UI:** en avstemming er bare **fullstendig** når hovedmåleren og alle undermålere som er erklært i perioden er satt opp og har dokumentert forbruk (fra M2c; i M5D var antallet fast åtte, `ChargingFacility.ExpectedSubMeterCount`, som er fjernet). Med sju eller færre undermålere er avstemmingen ufullstendig, og differansen beregnes ikke. Regelen ligger i `ChargingReconciler` (testbar), ikke i Razor. `ChargingOverview` (tall og rader for oversikten) beregnes også i Domain.

**Samlet registrering:** `ReadingSetCreate` leser skjemaet, kontrollerer hver målerstand med `MeterReading.CheckKwh` (så regelen finnes ett sted) og kaller `ChargingService.RegisterReadingSetAsync`. `MeterReadingSequenceException` har `MeterId`, så feilen vises ved riktig felt. Et avlesningssett lagres ikke som egen post; settet er avlesninger med samme `ReadAt`, og et delvis sett kan fullføres senere.

**Tid:** `ChargingInput` konverterer norsk lokal tid til UTC via `NorwegianTime.TryConvertToUtc`. Blazor leverer verdien fra `datetime-local` med sekunder (`yyyy-MM-ddTHH:mm:ss`) selv om nettleseren viser `HH:mm`; parseren godtar begge formater. Dette ble oppdaget i nettlesertesten og ikke av bUnit, fordi bUnit sender teksten som den er.

| Beslutning | Alternativ | Begrunnelse |
|---|---|---|
| Perioder til avstemming velges fra hovedmålerens avlesninger | Fri datovelger | Gir bare perioder som faktisk er avlest; ingen tilfeldige datoer som gir «mangler» overalt. |
| Tomt felt = ikke avlest, aldri 0 | Tomt tolkes som 0 | Manglende verdi skal aldri bli et tall som endrer differansen. |
| Statusen til laderen er administrativ og stopper ikke avlesninger | Blokkere avlesning for «Ikke i bruk» | Måleren teller strøm uansett; forbruket må kunne dokumenteres. |
| Korrigering og sletting per avlesning med nabokontroll | Redigerbar hel tabell | Hver endring kontrolleres mot kronologien, og sletting krever bekreftelse. |
| Ingen automatisk anslag av manglende verdier | Interpolere | Avstemmingen skal vise hva som er dokumentert, ikke hva som antas. |

## Sikkerhetskopiering (M5A)

M5A er bare **backupmotoren**: å lage en konsistent, kontrollert kopi av databasen. Gjenoppretting (M5B), skjermen (M5C) og Windows-pakken (M8) kom senere. Automatisk tidsplan for sikkerhetskopi er ikke laget. Alt ligger i `Infrastructure/Backup/`.

### Arkitektur

| Del | Ansvar |
|---|---|
| `IDatabaseBackup` | Den eneste kontrakten: `CreateBackupAsync(destinationPath, cancellationToken)` gir en `DatabaseBackupResult` (sti, størrelse, tidspunkt, siste migrering) eller kaster `DatabaseBackupException` med en `DatabaseBackupFailure` (`InvalidDestination`, `DestinationExists`, `SourceUnavailable`, `ValidationFailed`, `WriteFailed`). Brukergrensesnittet velger selv ordlyden for hver årsak senere. |
| `SqliteDatabaseBackup` | Utfører sikkerhetskopieringen. Registrert som singleton i `AddSameieHubInfrastructure` med databasestien (altså den samme stien programmet bruker, også `Database:Path`). Ingen Blazor-komponent kjenner til SQLite. |
| `DatabaseBackupValidator` | Kontrollerer at en fil er en komplett SameieHub-database. Skilt ut slik at **gjenopprettingen senere kan kontrollere en valgt fil med nøyaktig de samme reglene**. |

Backupkontrakten ligger i Infrastructure og ikke i Domain, fordi den handler om en databasefil og ikke om en forretningsregel. Web kan bruke den direkte (Web refererer Infrastructure). Det er ikke laget en generell «backup og restore»-abstraksjon.

### Slik gjennomføres sikkerhetskopien

1. **Kontroll av stedet** før noe opprettes: banen må være absolutt, ha et gyldig filnavn, ikke være en mappe, ikke være selve databasen (eller dens `-wal`/`-shm`/`-journal`-fil), mappen må finnes, og filen må ikke finnes fra før. Mappen opprettes **ikke** automatisk, og ingen mappe velges automatisk.
2. **SQLite sin innebygde backup** (`SqliteConnection.BackupDatabase`). Originalen åpnes **skrivebeskyttet** (`Mode=ReadOnly`), så den verken kan endres eller opprettes ved en feil. SQLite tar et konsistent øyeblikksbilde selv om programmet skriver samtidig. Det brukes aldri `File.Copy` på en aktiv database.
3. **Midlertidig fil:** kopien skrives til `.<navn>.<guid>.partial` i samme mappe som målet, så den siste flyttingen skjer på samme disk.
4. **Én enkelt fil:** kopien settes til `journal_mode = DELETE`, så det ikke følger med `-wal` og `-shm`.
5. **Validering** av den midlertidige filen (se under).
6. **Publisering:** filen får sitt endelige navn med `File.Move` **uten overskriving**. Er filen opprettet i mellomtiden, avvises det i stedet for å erstatte den.
7. **Opprydding** i `finally`: den midlertidige filen og eventuelle SQLite-sidefiler slettes, uansett utfall.

En sikkerhetskopi finnes dermed under sitt endelige navn **bare** hvis den er ferdig skrevet og har bestått alle kontroller. Én backup kjøres om gangen.

### Slik valideres den

`DatabaseBackupValidator.FindProblems(fil)` åpner filen skrivebeskyttet og returnerer en liste over problemer (tom liste = godkjent):
- `PRAGMA integrity_check` må gi nøyaktig «ok».
- `PRAGMA foreign_key_check` må ikke gi noen rader (ingen brutte relasjoner).
- Alle tabellene i EF-modellen må finnes (boenheter, styresaker, oppgaver, elbillading og møter).
- Alle migreringer programmet kjenner må være anvendt i `__EFMigrationsHistory`, så skjemaversjonen er riktig.
- En fil som ikke er en SQLite-database, mangler, eller er avkortet, gir et problem og ikke et unntak.

Radantall brukes **ikke** som kvalitetskriterium, og kopien sammenlignes ikke med originalen på radantall (databasen kan endres mens kopien lages). Resultatet er bare «vellykket» hvis listen er tom.

### Feil og ufullstendige filer

| Situasjon | Resultat |
|---|---|
| Ugyldig sted (tom, relativ, manglende mappe, en mappe, ugyldig filnavn, databasen selv) | `InvalidDestination`, ingenting opprettes |
| Filen finnes | `DestinationExists`, den eksisterende filen er uendret |
| Originalen mangler eller er ikke en SQLite-database | `SourceUnavailable`, ingen fil, og originalen opprettes ikke |
| Kopien feiler en kontroll (for eksempel brutte relasjoner eller manglende tabell) | `ValidationFailed`, den midlertidige filen slettes |
| Skrivefeil (manglende tillatelse, full disk) | `WriteFailed`, den midlertidige filen slettes |
| Avbrutt | `OperationCanceledException` før noen fil har fått sitt endelige navn |

### Sikkerhet og personopplysninger

- Sikkerhetskopien er en **fullstendig kopi av databasen** og inneholder eiernavn, telefonnumre, e-postadresser og alle andre data, **ukryptert**. Den må oppbevares like trygt som selve databasen, og ikke i en delt eller offentlig mappe.
- Motoren **velger aldri sted selv**. Stedet må oppgis av den som ber om backupen (senere: brukeren i en skjerm).
- Det logges bare filnavn, størrelse, årsakskode og typen indre feil, aldri mappenavn, unntaksmeldinger eller innhold fra databasen (testet).
- Ingen ekstern opplasting eller skylagring. Databasefiler og backuper committes aldri.

### Forhold som måtte avklares før gjenoppretting (M5B, avklart nedenfor)

1. **Hva skjer med programmet under gjenoppretting?** Programmet holder databasen åpen. Trolig må gjenopprettingen kreve at programmet startes på nytt (eller stoppes) slik at ingen forbindelser er åpne.
2. **Sikkerhetskopi av dagens database først.** Før en gjenoppretting erstatter noe, bør en ny backup av nåværende database lages (med motoren fra M5A), slik at en feilvalgt gjenoppretting kan angres.
3. **Kontroll av valgt fil** med `DatabaseBackupValidator` (samme regler). En fil fra en nyere programversjon (migreringer programmet ikke kjenner) må avvises tydelig, og en eldre fil må migreres.
4. **Atomisk erstatning** av databasefilen (og `-wal`/`-shm`), og hva som skjer hvis erstatningen mislykkes halvveis.
5. **Brukerens valg av sted og fil**, og hvordan brukeren kan vite hvilken backup som er nyest (filnavn med dato er ikke laget ennå).
6. **Anbefalt rutine for brukeren:** hvor ofte, hvor sikkerhetskopier lagres (ikke samme disk eller sky uten kryptering), og at backupen må beskyttes som personopplysninger.
7. **Mapping av feilårsaker til norske meldinger** i skjermen (`DatabaseBackupFailure` er laget for det).

## Gjenoppretting: arkitekturvalg (M5B)

Dette avsnittet ble skrevet **før** implementasjonen, og beskriver de spørsmålene som måtte avklares og valget som er tatt.

### Hva programmet holder åpent

- `AddDbContextFactory<SameieHubDbContext>` gir korte `DbContext`-instanser, men `Microsoft.Data.Sqlite` bruker **forbindelsespooling** som standard. Selv etter at en kontekst er avhendet, kan SQLite-forbindelsen bli stående åpen i poolen, og filen er da låst på Windows. Databasen er i tillegg i WAL-modus (det opprettes `-wal`- og `-shm`-filer).
- Programmet kan derfor **ikke trygt bytte databasefilen mens det kjører**: filen kan være låst, og en `-wal`-fil fra den gamle databasen som blir liggende ved siden av en ny hovedfil, kan ødelegge den nye databasen.

### Valg: gjenoppretting i to trinn, og selve byttet ved oppstart

1. **Klargjøring (`PrepareAsync`), kan kjøres mens programmet går.** Den valgte sikkerhetskopien kontrolleres og kopieres til en **egen arbeidskopi** i mappen `restore` ved siden av databasen. Er den eldre, oppgraderes arbeidskopien med EF Core-migreringer. Arbeidskopien kontrolleres på nytt, og en liten fil (`pending.json`, med SHA-256) skrives sist. Den aktive databasen og sikkerhetskopien røres ikke.
2. **Bytte (`ApplyPendingRestore`), kjøres ved neste oppstart, før noen forbindelse er åpnet.** Programmet kaller metoden rett etter at tjenestene er bygget og før migreringene. Da finnes ingen åpne forbindelser og ingen pooling, så filene kan flyttes trygt. Brukeren må altså **stenge programmet og starte det igjen** for at gjenopprettingen skal gjennomføres. Det er et bevisst valg framfor å prøve å bytte en aktiv database.

Ingen ekstern hjelpeprosess eller egen oppstartsfil trengs. Det eneste som endres i `Program.cs` er ett kall før migreringen.

### Hvordan databasen byttes uten å miste data

Alle filene ligger på samme disk (i `restore` ved siden av databasen), så hver flytting er en atomisk `File.Move`. Den gamle databasen **kopieres ikke, den flyttes** til `restore\before-restore-<tidspunkt>\` sammen med `-wal`, `-shm` og `-journal`. Dermed bevares nøyaktig den tilstanden den hadde, også endringer som ikke var skrevet tilbake fra WAL-filen, selv om den gamle databasen skulle være skadet. Mappen kan brukes direkte som en egen database. Bytte-trinnene føres i en **journal** (`restore\journal.json`) som skrives atomisk:

| Trinn | Journal | Hvis programmet stopper her |
|---|---|---|
| Arbeidskopien er kontrollert på nytt (SHA-256) | – | Ingenting er endret |
| Journal skrives, gamle filer flyttes én og én | `MovingOld` | **Tilbakeføring:** filene flyttes tilbake. Opprinnelig database er uendret. |
| Alle gamle filer er flyttet | `PlacingNew` | **Fullføring framover:** arbeidskopien flyttes på plass, men bare hvis dens SHA-256 stemmer med manifestet (se M5B-S) |
| Ny database på plass, journal ikke slettet ennå | `PlacingNew` | Opprydding, men bare hvis filen på databasebanen har samme SHA-256 som manifestet (se M5B-S) |

Ved neste oppstart leser programmet først journalen og ruller tilbake eller fullfører, så det aldri er en tilstand uten database eller med en blanding av gammel og ny. Etter en tilbakeføring slettes den klargjorte gjenopprettingen (den forsøkes ikke på nytt automatisk, slik at et gjentatt avbrudd ikke kan hindre programmet i å starte). Brukeren klargjør da en ny.

### Eldre og nyere sikkerhetskopier

Filen undersøkes (`BackupFileInspector`) og havner i én av fem kategorier:

| Kategori | Kjennetegn | Handling |
|---|---|---|
| Ugyldig | Ikke en SQLite-fil, avkortet, feil i `integrity_check`, brutte relasjoner | Avvises |
| Ikke SameieHub | Gyldig SQLite, men uten migrasjonshistorikken fra dette programmet | Avvises (feil database) |
| Nyere | Historikken inneholder migreringer dette programmet ikke kjenner | **Avvises tydelig.** En eldre programversjon må ikke åpne en nyere database. |
| Eldre | Gyldig, men mangler siste migreringer (må være et sammenhengende prefiks) | Oppgraderes i arbeidskopien med EF Core `Migrate()`, aldri i originalfilen |
| Gjeldende | Alle kjente migreringer, ingen ukjente | Brukes som den er |

Det er ikke laget noen egen migreringsmotor: EF Core `Database.Migrate()` dekker behovet, og oppgraderingen gjøres bare på arbeidskopien. Feiler den, slettes arbeidskopien og ingenting er endret.

### Andre sikkerhetsvalg

- **Demodatabasen:** motoren avviser både å gjenopprette *til* demodatabasen og å bruke selve demodatabasen som kilde. Kontrollen gjøres før noen mappe eller fil opprettes.
- **Aldri nåværende database som kilde**, og aldri en fil inne i `restore`-mappen.
- **Personopplysninger:** det logges bare resultattype og om en oppgradering ble gjort, aldri stier, filnavn eller innhold.
- **Backupfilen røres ikke:** den leses skrivebeskyttet via SQLites backup-API (arbeidskopien lages ikke med `File.Copy`).
- **Avgrensning i M5B:** ingen brukergrensesnitt (kom i M5C) og ingen automatisk sikkerhetskopiering.

### Gjenoppretting: slik er den laget (M5B)

Koden ligger i `Infrastructure/Restore/`: `IDatabaseRestore` (kontrakten), `SqliteDatabaseRestore` (motoren) og `BackupFileInspector` (avgjør hva slags fil en sikkerhetskopi er). Den er registrert som singleton i DI og kalt fra `Program.cs`. Brukergrensesnittet kom i M5C. Automatisk sikkerhetskopiering er ikke laget.

**Kontrakten:**

| Metode | Når | Hva |
|---|---|---|
| `PrepareAsync(backup)` | Mens programmet kjører | Kontrollerer sikkerhetskopien, lager en arbeidskopi i `restore\pending.db` (med SQLites backup-API fra en skrivebeskyttet forbindelse, aldri `File.Copy`), oppgraderer den om den er eldre, kontrollerer den med `DatabaseBackupValidator`, og skriver `pending.json` (med SHA-256) sist. Den aktive databasen og sikkerhetskopien røres ikke. |
| `ApplyPendingRestore()` | Ved oppstart, før noen forbindelse | Verifiserer arbeidskopien på nytt, flytter den gamle databasen og sidefilene til `restore\before-restore-<tidspunkt>\`, og flytter arbeidskopien på plass. Fullfører eller angrer en avbrutt gjenoppretting. Kaster ikke: programmet skal alltid kunne starte. |
| `GetPending()`, `CancelPending()`, `GetLastOutcome()` | Når som helst | Brukergrensesnittet (M5C) viser hva som venter, kan avbryte det, og forteller utfallet etter omstart (`restore\last-restore.json`). |

**Utfall (`RestoreOutcomeKind`):** `NothingPending`, `Applied`, `AppliedAfterRecovery`, `RolledBack`, `Rejected`, `Unresolved` (programmet stopper, se under).

**Hva som avvises ved klargjøring (`DatabaseRestoreFailure`):** manglende, ødelagt eller avkortet fil (`InvalidBackup`), gyldig SQLite som ikke er SameieHub (`NotSameieHubDatabase`), en nyere programversjon (`NewerVersion`), en eldre som ikke lot seg oppgradere (`UpgradeFailed`), demodatabasen som mål eller kilde (`DemoDatabaseNotAllowed`), selve den aktive databasen (`SourceIsTheLiveDatabase`) og skrivefeil (`WriteFailed`). Demo-kontrollen skjer først, før noen mappe eller fil opprettes.

### Slik gjenoppretter du manuelt hvis noe går galt

- **Normalt:** den gamle databasen ligger i `restore\before-restore-<tidspunkt>\` med sine sidefiler under de opprinnelige navnene. For å gå tilbake: lukk programmet, flytt filene i den mappen til databasemappen (over den nye), og start programmet.
- **Etter et avbrudd** trenger du ikke gjøre noe: neste oppstart fullfører eller angrer gjenopprettingen selv (se tabellen over). Resultatet står i `restore\last-restore.json` og i loggen (bare typen utfall, ingen stier eller innhold).

### Begrensninger

- **Programmet må startes på nytt** for at gjenopprettingen skal skje (valgt bevisst). Siden (M5C) forklarer det og viser utfallet etter omstart.
- **Plass:** arbeidskopien tar like mye plass som en database, og de gamle databasene i `restore` slettes aldri automatisk (ingen opprydding er laget).
- **Samme disk:** arbeidsmappen ligger ved siden av databasen. Det gjør hvert flytt atomisk, men betyr at `restore` ikke kan ligge på en annen disk.
- **Tillatelser og disk full** er ikke testet direkte (kan ikke simuleres trygt). Feilen oversettes til `WriteFailed`, og en halvferdig arbeidskopi fjernes eller ryddes ved neste oppstart.
- **Én samtidig operasjon** per motor. To programforekomster mot samme database støttes ikke (programmet er for én bruker).
- **Sikkerhetskopier er ukrypterte** og inneholder personopplysninger. Det gjelder også `restore`-mappen.

### Sikkerhetskontroll av gjenopprettingen (M5B-S)

En målrettet gjennomgang av samspillet mellom `ApplyPendingRestore`, `Recover`, `PutOldFilesBack`, `Program.cs` og `MigrateSameieHubDatabaseAsync` fant **seks konkrete svakheter**. Alle er rettet og har regresjonstester.

| # | Svakhet som ble bekreftet | Hva som kunne skje | Retting |
|---|---|---|---|
| 1 | `Program.cs` fortsatte til `MigrateSameieHubDatabaseAsync()` også når gjenopprettingen feilet uventet (`Failed`) | Hvis den gamle databasen var flyttet til side, **opprettet migreringen en ny, tom database** på databasebanen | Utfallet heter nå `Unresolved`, og programmet **stopper med avslutningskode 1 før migreringen**. Ingen database opprettes. |
| 2 | `Recover()` godtok **en vilkårlig fil** på databasebanen som bevis på at den nye databasen var på plass, og slettet den klargjorte kopien | En tom database laget av en tidligere mislykket oppstart ble tatt for den gjenopprettede | Filen på banen godtas bare hvis **SHA-256 er lik den i `pending.json`**. Ellers `Unresolved`, og den klargjorte kopien beholdes. |
| 3 | `PutOldFilesBack()` hoppet stille over en fil når noe allerede lå på den opprinnelige banen, og tilbakeføringen ble likevel meldt som vellykket | Den gamle databasen ble liggende i `before-restore-…` mens programmet startet på en annen fil | Før flytting tas **SHA-256 av hver gammel fil** og lagres i journalen. En tilbakeføring regnes bare som sikker når **hver fil er tilbake med nøyaktig samme sjekksum**. Ellers `Unresolved`, og journalen beholdes. |
| 4 | En skadet eller mangelfull journal (ugyldig JSON, `null`, tomt objekt, ukjent tilstand, stier i filnavn) kunne gi `Failed` og dermed punkt 1 | Som punkt 1 | Journalen valideres: kjent tilstand, mappenavn og filnavn uten stier, sjekksum for hver fil. Alt annet gir `Unresolved`. |
| 5 | Manifestet ble slettet **før** journalen, så et avbrudd mellom de to ga journal uten bevis for hva som var plassert | Recovery kunne ikke bekrefte den nye databasen | Journalen slettes først. Står manifestet igjen uten arbeidskopi, gjenkjennes den plasserte databasen på sjekksummen (`AppliedAfterRecovery`). |
| 3b | Et avbrudd *under* tilbakeføringen kunne ikke gjenopptas trygt | – | `PutOldFilesBack` er idempotent: den flytter bare filer som mangler på originalbanen, og journalen slettes først når alt er bekreftet. En ny oppstart fortsetter der den slapp. |

### De tre tilstandene

| Tilstand | Når | Hva programmet gjør |
|---|---|---|
| **1. Sikker tilbakeføring** | Ingen gjenoppretting ventet, avvist (arbeidskopien var ikke lenger gyldig), ikke startet (journal kunne ikke skrives), eller avbrutt og tilbakeført | Originaldatabasen er uendret, og for en tilbakeføring **bekreftet** med sjekksummene. Programmet starter normalt (`NothingPending`, `Rejected`, `RolledBack`). |
| **2. Vellykket gjenoppretting** | Den nye databasen er plassert og bekreftet med sjekksummen fra manifestet | Programmet starter normalt (`Applied`, `AppliedAfterRecovery`). |
| **3. Uavklart** | Skadet journal; en fil på databasebanen som ikke er bekreftet; en originalfil som ikke kommer tilbake med riktig sjekksum; en låst fil; uventet I/O-feil | **Programmet stopper kontrollert før migreringen** (`Unresolved`, avslutningskode 1, melding i konsollen). Ingenting flyttes eller slettes mer. |

### Avbruddspunkter som er kontrollert

| Punkt | Resultat ved neste oppstart |
|---|---|
| Journalen er skrevet, ingenting flyttet | Tilbakeført (originalen bekreftet) |
| Én eller flere (men ikke alle) gamle filer er flyttet | Tilbakeført (originalen bekreftet) |
| Alle gamle filer er flyttet (journalen sier `PlacingNew`) | Fullført, bare hvis arbeidskopien har riktig sjekksum |
| Den nye databasen er plassert, journalen er ikke slettet | Fullført (sjekksummen bekrefter den plasserte filen) |
| Den nye databasen er plassert og journalen er slettet, manifestet står igjen | Gjenkjent på sjekksummen |
| Programmet avbrytes under selve tilbakeføringen | Gjenopptas og bekreftes |
| Journalen er skadet eller mangelfull (fire varianter) | `Unresolved`, alt beholdes |
| En vilkårlig fil ligger på databasebanen (både ved `MovingOld` og `PlacingNew`) | `Unresolved`, alt beholdes |
| En fil er låst under tilbakeføring | `Unresolved`, ingen database opprettes. Når filen er fri, fullføres tilbakeføringen ved neste oppstart. |
| Database i bruk under bytte | Tilbakeført og bekreftet |

### Hvis gjenopprettingen står uavklart: slik redder du den gamle databasen

Programmet stopper med meldingen «SameieHub stopped: an interrupted database restore could not be resolved safely». **Ingenting er slettet, og ingen ny database er opprettet.**

1. **Lukk alle SameieHub-vinduer** og andre programmer som kan holde databasefilen åpen. Prøv å starte programmet på nytt: er årsaken en låst fil, løser det seg ofte da (neste oppstart gjenopptar).
2. **Ta en kopi av hele mappen med databasen** (databasefilen og mappen `restore`) før du gjør noe annet.
3. Åpne `restore`-mappen. Den gamle databasen ligger i `before-restore-<tidspunkt>\` med sine `-wal`, `-shm` og `-journal`-filer under de opprinnelige navnene. Den klargjorte nye databasen er `pending.db`.
4. **For å gå tilbake til den gamle databasen:** flytt alle filene fra `before-restore-<tidspunkt>` til databasemappen (der `sameiehub.db` skal ligge). Finnes det en annen databasefil der, flytt den til side først (ikke slett den). Slett deretter `journal.json`, `pending.json` og `pending.db` fra `restore`, og start programmet.
5. **For å bruke den gjenopprettede databasen i stedet:** fjern databasefilen i databasemappen (flytt den til side), kopier `pending.db` dit som `sameiehub.db`, slett `journal.json` og `pending.json`, og start programmet. Den ordinære sikkerhetskopien du valgte finnes også fortsatt som egen fil.
6. Er du usikker: behold kopien fra punkt 2 og få hjelp. Filene i `restore` er det som gjør alt mulig å redde.

Filen `restore\last-restore.json` forteller siste utfall.

### Begrensninger av kontrollen

- **Sjekksummene bekrefter at filene er identiske med dem vi flyttet, ikke at innholdet er riktig** (det kontrolleres separat med integritets- og skjemakontrollen ved klargjøring). En original som allerede var skadet, blir tilbakeført skadet, men uendret.
- **Sjekksum koster tid** i forhold til størrelsen på databasen (ett gjennomløp av hver fil ved bytte). For et lite sameie er det ubetydelig.
- **Uavklart betyr stopp:** programmet gjør ingen forsøk på å gjette. Det er bevisst, men brukeren må følge fremgangsmåten over.
- **Lås fra virusskanner** kan gi en midlertidig `Unresolved`. Neste oppstart løser det normalt.
- **Strømbrudd midt i en enkelt filflytting** er ikke testet (garantert atomisk av filsystemet), og tillatelse- og diskfeil er ikke testet direkte.

## Sikkerhetskopi og gjenoppretting i brukergrensesnittet (M5C)

Siden `/innstillinger/sikkerhetskopi` (menyvalget «Sikkerhetskopi») gjør motorene fra M5A og M5B tilgjengelige for et styremedlem. Den bygger ingen ny sikkerhetslogikk: alt går gjennom `IDatabaseBackup` og `IDatabaseRestore`, og siden gir motorene aldri annet enn en midlertidig fil den selv har mottatt.

### Hvordan nedlasting fungerer (uten offentlig adresse)

Blazor Interactive Server har ingen vanlig nedlastingsadresse å bruke, og en statisk URL til en databasefil ville vært en sikkerhetsrisiko. Derfor:
1. `BackupTransfer.CreateDownloadAsync()` lager sikkerhetskopien med M5A-motoren i en **privat midlertidig mappe** (`transfer\<tilfeldig>`) ved siden av databasen, med et filnavn som `SameieHub-sikkerhetskopi-2026-11-23-1353.db` (norsk dato og klokkeslett, ingen personopplysninger).
2. Siden sender filen til nettleseren som en **strøm** (`DotNetStreamReference`) over den eksisterende Blazor-forbindelsen, til en liten JavaScript-modul (`BackupPage.razor.js`). Modulen lager en midlertidig adresse som bare finnes i den ene nettleserfanen (`URL.createObjectURL`) og starter nedlastingen.
3. Så snart nettleseren har mottatt filen (eller noe feiler) **slettes den midlertidige mappen**. Det finnes ingen adresse på serveren som peker på en databasefil, og ingen minimal-API-rute.

Nettleseren lagrer filen i nedlastingsmappen sin. Siden sier at filen må flyttes til et trygt sted og at den inneholder personopplysninger og ikke er kryptert.

### Hvordan filvalg fungerer (ingen filbane fra klienten)

Et vanlig HTML-filfelt gir **ikke** en lokal filbane til serveren, bare selve innholdet. Siden bruker derfor Blazors `InputFile`:
1. Brukeren velger en fil som slutter på `.db`. Nettleseren oppgir filens navn og innhold, aldri en bane.
2. `BackupTransfer.ReceiveUploadAsync()` kopierer innholdet i en strøm til `transfer\<tilfeldig>\upload.db`. **Filen får alltid det faste navnet `upload.db`** i en egen tilfeldig mappe. Navnet nettleseren sendte brukes bare til visning, etter at alle baneskilletegn og kontrolltegn er fjernet, og er aldri en del av en bane.
3. **Størrelsesgrense:** 200 MB (`BackupTransfer.DefaultMaxUploadBytes`). Både `InputFile` og kopieringen håndhever den. En tom fil avvises.
4. Filen **inspiseres** (`BackupFileInspector`) og innholdet telles (`BackupContentSummary`, bare antall, ingen navn). Er den ugyldig, ikke fra SameieHub eller fra en nyere versjon, vises en forståelig melding og den midlertidige filen slettes med en gang.
5. Filen slettes uansett utfall: etter forberedelsen, når brukeren velger en annen fil eller avbryter, når siden forlates (`IDisposable`), og ved et avbrutt opplasting (opprydding i `catch`). Gamle midlertidige mapper (over en time) slettes når siden åpnes.

Filtypen `.db` er bare en hjelp for brukeren. Den virkelige kontrollen er inspeksjonen og de tre M5B-kontrollene (sjekksum, validering, versjon).

### Slik bekreftes gjenoppretting

| Trinn | Hva som skjer | Hva som er endret |
|---|---|---|
| 1. Velg fil | Opplasting, kontroll og sammenligning «nå» mot «i sikkerhetskopien» (boenheter, styresaker, oppgaver, ladere, avlesninger) | Ingenting |
| 2. «Gjenopprett denne sikkerhetskopien …» | Bekreftelsesboks (`role="alertdialog"`) som sier at alle data erstattes, at dagens data tas vare på, og at ingenting skjer før omstart | Ingenting |
| 3. «Ja, forbered gjenopprettingen» | `IDatabaseRestore.PrepareAsync` (full M5B-kontroll, oppgradering av eldre versjon på arbeidskopi) | Bare arbeidskopien i `restore` |
| 4. Venter på omstart | Siden viser hva som venter og hva brukeren må gjøre, og «Avbryt gjenopprettingen» (`CancelPending`) | Ingenting før omstart |
| 5. Omstart | `ApplyPendingRestore` (M5B) bytter databasen før noen forbindelse åpnes | Databasen er erstattet, den gamle er tatt vare på |
| 6. Resultat | En beskjed på forsiden og på siden (`RestoreResultNotice`) fra `GetLastOutcome()`, som brukeren kan skjule (`ClearLastOutcome()`) | – |

Gjenopprettingen forberedes først når brukeren bekrefter, så en forlatt side etterlater aldri en ventende gjenoppretting som ville blitt gjennomført ved neste omstart uten at noen ba om det. Siden kan ikke omgå M5B: motoren gjør alle kontrollene på nytt, og avviser demodatabasen (`DemoDatabaseNotAllowed`), den aktive databasen, nyere versjoner og feil databaser. En uavklart tilstand ved oppstart stopper programmet (M5B-S) og kommer aldri så langt som til siden.

**Hva brukeren må gjøre ved omstart:** i Windows-versjonen velge «Avslutt og start på nytt» (M8-5). Ellers lukke SameieHub (programmet/vinduet det kjører i, ikke bare nettleseren) og starte det på nytt. Gjenopprettingen gjennomføres da automatisk, og resultatet vises på forsiden.

### Små tillegg i motorene (M5C)
- `IDatabaseRestore.ClearLastOutcome()` slik at en beskjed ikke vises om og om igjen.
- `PrepareAsync(..., displayName)`: navnet brukeren valgte vises som navn på den ventende gjenopprettingen (opplastingen har et midlertidig navn). Navnet brukes bare til visning.
- `BackupTransfer` og `BackupContentSummary` (nye) i `Infrastructure/Backup`.

### Begrensninger
- **Opplasting går via forbindelsen mellom nettleseren og programmet** og er derfor tregere for store filer enn en vanlig nedlasting. For et lite sameie (databasen er et titalls MB) er det uproblematisk.
- **Nettleseren bestemmer hvor filen lagres** (vanligvis nedlastingsmappen). Programmet kan ikke velge en annen disk eller mappe for brukeren.
- **Ingen automatisk eller planlagt sikkerhetskopi**, og ingen skylagring.
- **Omstart ved utviklingsstart og demo må gjøres for hånd.** Bare Windows-versjonen kan starte seg selv på nytt (M8-5).
- Gamle databaser i `restore` slettes aldri automatisk.

## Windows-vertsmodus (M8-1)
Programmet har to startmåter. Den vanlige er uendret. Den andre (`--windows-host`) brukes av den selvstendige Windows-versjonen: loopback med tilfeldig port, instanssperre, kontroll av databaseversjon, sikkerhetskopi før migrering, loggfil og vertsnavnkontroll. Valget, rekkefølgen, funn og det som ikke er prøvd, står i [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg A. Backupmotoren og restoremotoren er ikke endret. `DatabaseUpgrader` lager en egen kopi fordi motoren bare godtar en komplett, ferdig migrert database.

### Tilgangsbeskyttelse i Windows-modus (M8-3)
I Windows-modus ligger en vakt (`AccessGuardMiddleware`) først i pipelinen. Alt unntatt `/start` krever en sesjonscookie, og `Origin` og `Sec-Fetch-Site` kontrolleres for alle forespørsler, også Blazor-WebSocket. Cookien fås ved å løse inn en engangskode som programmet gir til nettleseren det selv åpner. Sesjonen og kodene ligger bare i minnet. En andre start ber det kjørende programmet åpne en ny fane gjennom en navngitt pipe som bare den nåværende Windows-brukeren har tilgang til. Se [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg C, for forløpet, valgene (blant annet hvorfor ikke ASP.NET Cores cookie-autentisering) og gjenværende risiko. Utviklingsstarten og demoen har ingen vakt.

### Utløpt sesjon og åpne sider
Blazor holder forbindelsen åpen etter at siden er lastet, så vakten alene ser ikke at sesjonen utløper. Vakten legger derfor en sesjons-id (en hash, ikke cookien) på forespørselen, Blazor beholder den for forbindelsen, og `SessionCircuitHandler` kontrollerer den for hver melding. Er sesjonen utløpt, avvises meldingen og siden lastes på nytt.

### Installasjon og kjørende program (M8-4)
Den publiserte `SameieHub.exe` bruker alltid beskyttet Windows-modus, og ingen innstilling kan slå vakten av. Programmet viser to navngitte mutexer til installasjonsprogrammet (`SameieHub.Running` mens det kjører, og det sjekker `SameieHubSetup` mens en installasjon pågår), og pipen har en kommando til: `STOP`, som får programmet til å avslutte som ved Ctrl+C. Se [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg D.

### Avslutning, omstart og Om (M8-5)
`ShutdownService` (singleton, registrert i `WebAppSetup`) er den eneste veien til å stoppe programmet fra grensesnittet, og den gjør noe bare i Windows-modus. Knappen i sidemenyen (`ShutdownControl`) og pipekommandoen `STOP` bruker den begge. Den planlegger `StopApplication()` etter 1,5 sekunder og varsler alle åpne sider, som bytter innholdet med en melding (`ShutdownNotice` i `MainLayout`). Det finnes ingen HTTP-adresse for dette: forespørselen kommer over Blazor-forbindelsen som tilgangsvakten beskytter. Ved «Avslutt og start på nytt» merker tjenesten at programmet skal starte igjen. `Program.cs` starter da `SameieHub.exe` på nytt (`RestartLaunch`), men først etter at instanssperren og databasen er frigitt, og det nye programmet venter på prosessen og sperren (`--restarted-after=<nummer>`) før en ventende gjenoppretting gjennomføres i den vanlige oppstarten. `AppVersion` leser versjonen fra assemblyen, og `/om` viser den. Se [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg E.

## Oppstart etter en avbrutt migrering

### Årsaken
EF Core markerer en pågående migrering med én rad (`Id = 1`) i tabellen `__EFMigrationsLock`. Raden skrives før migreringens transaksjon og slettes etterpå. Drepes prosessen imellom (strømbrudd, Oppgavebehandling, krasj), ruller SQLite tilbake selve migreringen, men raden blir liggende. Neste `MigrateAsync` spør da hvert sekund om raden er borte, **uten tidsgrense**, også når ingen migrering gjenstår. Microsofts råd er å slette raden manuelt («Handling abandoned locks»). EF Core har ingen innstilling for tidsgrense eller automatisk opprydding, men den asynkrone ventingen kan avbrytes.

Raden inneholder bare et tidspunkt. Den sier ikke hvilken prosess som laget den, så alder alene kan ikke skille en pågående migrering fra en etterlatt lås.

### Hvorfor observasjonstid og enerett ikke er nok
Den første utgaven slettet en rad som var uendret i 5 sekunder når SQLite ga enerett. En kontroll 4. desember 2026 med en **ekte EF-migrering uten SameieHubs vern**, satt på pause rett etter at den hadde tatt låsen, viste:

| Journalmodus | Resultat med den gamle regelen |
|---|---|
| WAL | nektet: den åpne forbindelsen hindret enerett |
| Rollback (`DELETE`) | **låsen til den levende migreringen ble slettet** |

SQLite ser bare transaksjoner og (i WAL) forbindelser som har lest databasen. EF Cores lås holdes utenfor begge. WAL-resultatet bygger dessuten på at det andre programmet holder forbindelsen åpen, noe SameieHub ikke kan stole på. En eldre SameieHub eller `dotnet ef` kan altså arbeide uten at databasen ser opptatt ut. Observasjonstiden er derfor fjernet.

### Strategien (`Persistence/MigrationSafety.cs`)
En låserad fjernes automatisk **bare når SameieHub kan bevise at den er sin egen**.

```mermaid
flowchart TD
    A[Oppstart] --> B{Fillåsen ledig innen 30 s?}
    B -- nei --> X[Stopp: en annen SameieHub oppgraderer]
    B -- ja --> C[Kontroller databasen og ta sikkerhetskopi ved behov]
    C --> D{Rad i __EFMigrationsLock?}
    D -- nei --> M[Migrer innenfor tidsgrensen, og noter låseraden]
    D -- ja --> E{Er raden den som er notert i fillåsen?}
    E -- nei --> Y[Stopp: ukjent opphav, raden beholdes]
    E -- ja --> F{Gir SQLite enerett?}
    F -- nei --> Z[Stopp: databasen er i bruk]
    F -- ja --> G[Slett raden] --> M
```

**Beviset:** `<databasefil>.migration-lock` åpnes med `FileShare.None` og holdes gjennom kontrollen og migreringen. I det øyeblikket EF Core har satt inn låseraden, skriver `LockRowRecorder` radens tidspunkt gjennom til disken i den filen. Finner en senere start den samme raden mens den selv holder fillåsen, har programmet som noterte den avsluttet. Ingen andre kan ha tatt låsen imens, for tabellen har plass til bare én rad.

| Vern | Hva det gjør |
|---|---|
| **Fillås** med hele databasenavnet (`a.db` og `a.sqlite` får hver sin) | to utgaver av SameieHub kontrollerer aldri samtidig. Windows slipper låsen når prosessen dør |
| **Notert låserad** | skiller egen etterlatt lås fra alle andre |
| **Enerett i SQLite** ved sletting | sletter ikke mens noen leser eller skriver. Det er et tillegg, ikke beviset |
| **Tidsgrense** (5 minutter, kan settes til 1–240 med `Database:MigrationTimeoutMinutes`) | ingen evig venting. Ugyldig verdi stopper starten med en melding |
| **Kontrollert fjerning** (`--remove-migration-lock`) | for rader av ukjent opphav: en person velger den, programmet tar sikkerhetskopi først, krever enerett, fjerner raden og avslutter |

Sikkerhetskopien før en oppgradering tas **før** låseraden røres. Windows-starten (`DatabaseUpgrader`) og utviklingsstarten (`MigrateSameieHubDatabaseAsync`) bruker det samme vernet. Ved gjenoppretting fjernes tabellen `__EFMigrationsLock` fra **arbeidskopien**, som bare gjenopprettingen bruker. Selve kopifilen endres ikke.

Tidsgrensen er vurdert mot målinger med oppdiktede data på utviklingsmaskinen: oppgradering fra versjon 1 tok omtrent 1 s med 10 000 avlesninger og 8 s med 1 000 000. Fem minutter har derfor god margin, og kan økes for senere, tyngre migreringer.

### Alternativer som ble vurdert

| Alternativ | Hvorfor ikke |
|---|---|
| Slette raden ved hver oppstart | kan slette låsen til en migrering som pågår |
| Slette når raden er gammel nok, eller uendret en stund med enerett | viser ikke om prosessen lever (se målingen over) |
| Aldri slette automatisk | trygt, men hvert avbrudd ville krevd at brukeren kjørte en kommando |
| Lagre prosess-ID ved siden av raden | prosess-ID-er gjenbrukes |
| Egen `IHistoryRepository` | bygger på interne typer i EF Core |
| Bare `InstanceLock` | den finnes bare i Windows-modus |

### Gjenstående risiko

- `LockRowRecorder` kjenner igjen teksten i EF Cores kommando. Endres den i en ny versjon, fjernes ingen rader automatisk; testen `AMigration_RecordsTheLockRowItTook` feiler da.
- Drepes programmet i øyeblikket mellom at låsen tas og noteres, regnes raden som ukjent, og må fjernes med kommandoen.
- Versjon 1.0 noterer ingenting. En lås den etterlater, må fjernes med kommandoen.
- Den kontrollerte fjerningen kan ikke selv bevise at ingen arbeider med databasen. Derfor ber veiledningen om omstart av PC-en først.
- Samme databasefil nådd gjennom ulike skrivemåter (for eksempel et kort 8.3-navn) kan få ulike fillåser. Automatisk sletting er likevel trygg, siden den krever at nettopp den raden er notert.
- Tidsgrensen virker mellom SQL-setninger. En migrering som ikke kjører i én transaksjon (for eksempel en framtidig ombygging av en tabell), kan etter et avbrudd være halvveis; sikkerhetskopien i `pre-migration` er da veien tilbake.
- En start rett etter at et program er tvangsavsluttet, kan få en forbigående I/O-feil fra SQLite (sett i testkontrollen på byggeserveren, ikke i selve oppstarten). Prøv igjen.

## Møteadministrasjon

Krav og tabeller står i [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md). Lagdelingen er den samme som for de andre modulene: `Meetings`-sidene kaller `MeetingService`, som bruker `IMeetingRepository` (implementert av `EfMeetingRepository`).

- **Én tjeneste for hele møtet.** Agenda, deltakere og vedtak har ingen mening uten møtet, så de har ikke egne tjenester eller repositories. Alternativet, ett par per tabell, ville gitt flere klasser uten egne regler.
- **Én vei til låsingen.** Alle endringer går gjennom `Meeting.MarkChanged`, som spør `MeetingStatusRules.EnsureCanEdit`. Statusendringer går gjennom `Meeting.ChangeStatus`, som spør `EnsureCanChange`. Dermed finnes reglene bare ett sted.
- **Referatversjonen er en kopi, ikke en visning.** Ved godkjenning lagres hele møtet som JSON (`MeetingSnapshot`) i samme transaksjon som statusen. Alternativet, å versjonere hver tabell, er mye mer komplisert.
- **Hver lagring er én transaksjon:** endringen og møtets `UpdatedAt` lagres med ett kall til `SaveChanges`.
- **Fremmednøkler er `RESTRICT`**, unntatt koblingen mellom vedtak og oppfølgingsoppgave.

## M2c: fleksibelt antall undermålere

**Beslutninger (eieren, 6. desember 2026):** (1) skapnummer er et heltall 1–99 på undermåleren, uten skaptabell; (2) versjon 1 overføres som en erklæring på åtte bare når nøyaktig åtte plasser med undermåler er registrert; (3) en avstemming kan være fullstendig med et oppgitt, men ikke fysisk kontrollert antall, og er da merket.

```mermaid
flowchart LR
    S[FacilitySetup: erklært antall med gyldig fra] --> R[ChargingReconciler]
    M[Meters: plasser og fysiske målere i perioden] --> R
    L[MeterReadings] --> R
    R --> V[ChargingReconciliation: forventet, avlest, manglende, differanse]
    S --> O[FacilityOverview: skap, tall og avvik]
    M --> O
```

| Valg | Alternativ | Begrunnelse |
|---|---|---|
| Egen tabell `FacilitySetups`, bare tillegg | felt på anlegget som overskrives | historikk bevares, og en tidligere periode kan avstemmes etter regelen som gjaldt da |
| Antallet erklæres, regnes ikke ut | avledet fra ladere eller målere | en installert måler som ikke er registrert, kan bare oppdages mot et oppgitt tall |
| Skap som tall på måleren | skaptabell | ingen nytt lag; tabellen `Meters` bygges om én gang for å endre sjekkregelen |
| Avvik mellom erklæring og registrering i delintervaller | én sammenligning for hele perioden | en måler som installeres eller tas ut midt i perioden, gir ikke falsk feil; avvik på under 24 timer tolereres |
| Eksisterende `IChargingFacilityRepository` utvidet | nytt grensesnitt | ingen nytt grensesnitt uten godkjenning |

Begreper: *plass* er hovedmåleren eller undermåleren til en lader; *fysisk måler* er en enkelt installert måler (M2b) som kan bytte ut en annen på samme plass. Forbruk regnes per fysisk måler og summeres per plass. En måler uten avlesning er aldri 0; en avlest måler som ikke brukte noe, er 0. Differansen forklares ikke som tap eller standby. Klassene ligger i `Domain/FacilitySetup.cs`, `Domain/FacilityOverview.cs` og `Domain/ChargingReconciliation.cs`; siden i `Web/Components/Pages/Charging/FacilitySetupPage.razor`.

## M2d: avlesningsrunder

En runde samler avlesningene av alle målere som skal leses av på ett tidspunkt. Modellen følger Ladeavlesning (tilstandene `Draft`, `Completed` og `Cancelled`; én avlesning per måler og runde; alle avlesninger har rundens tidspunkt), uten import og synkronisering.

```mermaid
stateDiagram-v2
    [*] --> Draft: åpne runde
    Draft --> Draft: registrer, knytt, korriger, kontroller
    Draft --> Completed: fullfør (alt avlest og kontrollert)
    Draft --> Cancelled: avbryt med begrunnelse
    Completed --> [*]
    Cancelled --> [*]
```

```mermaid
erDiagram
    ReadingRounds ||--o{ ReadingRoundReadings : "knytter"
    MeterReadings ||--o{ ReadingRoundReadings : "høyst én aktiv runde"
    ReadingRounds ||--o{ ReadingRoundMeters : "forventet ved avslutning"
    Meters ||--o{ ReadingRoundMeters : ""
    Meters ||--o{ MeterReadings : ""
```

| Valg | Alternativ | Begrunnelse |
|---|---|---|
| Koblingstabell `ReadingRoundReadings` | kolonne `ReadingRoundId` på `MeterReadings` | en ny kolonne med fremmednøkkel hadde bygd om `MeterReadings`, som flere tabeller peker på. Med en egen tabell er ingen eksisterende rad eller tabell endret |
| Tre tilstander | flere (for eksempel «Kontrollert» eller «Åpnet på nytt») | samme tilstander som Ladeavlesning. «Kontrollert» er et tidspunkt på utkastet som fjernes ved endring, og en fullført runde åpnes aldri på nytt: rettelser er revisjoner av avlesningene |
| Forventede målere beregnes for utkast og lagres ved avslutning | lagre ved opprettelse | et utkast må følge et målerbytte som skjer mens det er åpent, mens en avsluttet runde ikke skal endres av byttet |
| Planlegg i transaksjonen (som M2b) | les først, lagre etterpå | alle regler leser det som er lagret i samme transaksjon som lagrer resultatet. Eget `IReadingRoundRepository` med to metoder, ingen ny tjeneste mot databasen |
| `Revision` på runden, sendt med fullfør, kontroller og avbryt | låse runden, eller la siste skriver vinne | to faner kan ikke avgjøre ut fra ulike tilstander. Registrering av en måler trenger ikke nummeret, for to ulike målere kan registreres samtidig og samme måler avvises |
| Avbrutt runde sletter bare avlesningene runden selv registrerte (`CreatedByRound`), logisk og med begrunnelse | slette alle tilknyttede, eller beholde alle | tall fra en avbrutt runde skal ikke stå i avstemmingen, men en avlesning som fantes fra før (`LinkedLater`) er ikke rundens, og skal aldri forsvinne fordi noen åpnet og avbrøt en runde. Den frigjøres (`ReleasedAt`) og er en vanlig avlesning igjen |
| Tidspunktet til en avlesning i en runde er låst | tillate å flytte den | alle avlesninger i en runde har samme tidspunkt, slik Ladeavlesning forutsetter |
| Eksisterende avlesninger knyttes bare på forespørsel («Knytt til runden»), én og én | knytte automatisk når runden åpnes eller i migreringen | en gjetning på hvilke avlesninger som hører sammen kan være feil. En runde som åpnes skal ikke endre noe som allerede finnes. Rundesiden tilbyr avlesningene på nøyaktig rundens tidspunkt, og merker dem «knyttet i etterkant» |
| Koblingen har opprinnelse og frigjøringstidspunkt; unik indeks bare for aktive koblinger (`"ReleasedAt" IS NULL`) | slette koblingen ved avbrudd | historikken om at avlesningen var knyttet bevares, og avlesningen kan knyttes til en ny runde |

Reglene ligger i `Domain/ReadingRoundRules.cs` (ingen lagring), tilstanden i `Domain/ReadingRound.cs`, og `Domain/ReadingRoundService.cs` kaller dem. `Infrastructure/Persistence/EfReadingRoundRepository.cs` leser registeret, kaller planen og lagrer alt i én transaksjon. Endringer av en avlesning som hører til en runde (`EfMeterReadingRepository.SaveChangeAsync`) øker i samme transaksjon rundens `Revision`, fjerner kontrollen i et utkast, og avviser flytting av tidspunktet og gjenoppretting i en avbrutt runde. Databasen har egne sperrer: ett utkast om gangen, ett tidspunkt per runde som ikke er avbrutt, én aktiv runde per avlesning, og restriktive fremmednøkler. Migreringen `AddReadingRoundLinkOrigin` legger til `Origin` og `ReleasedAt` (eksisterende koblinger blir `LinkedLater`, som er det trygge valget) og bygger om den unike indeksen.

#### Strømfakturaer (M3a)

Fakturabeløp og målt strøm er to atskilte ting: tabellene `PowerInvoices`, `PowerInvoiceLines` og `PowerInvoiceRevisions` peker bare på anlegget (`ChargingFacilities`) og på hverandre, aldri på målere, avlesninger eller runder. Det er en egen test på.

```mermaid
erDiagram
    ChargingFacilities ||--o{ PowerInvoices : "gjelder"
    PowerInvoices ||--o{ PowerInvoiceLines : "linjer (valgfrie)"
    PowerInvoices ||--o{ PowerInvoiceRevisions : "historikk"
    PowerInvoices |o--o{ PowerInvoices : "rettes av"
```

| Valg | Alternativ | Begrunnelse |
|---|---|---|
| Samme mønster som runder: `IPowerInvoiceRepository` med `ReadAsync` og `SaveAsync(plan)` | metoder per handling | reglene leser alle fakturaer i samme transaksjon som lagrer resultatet, så duplikat og utdatert skjermbilde avgjøres på det som er lagret nå |
| Historikk som tekst (`SnapshotJson`) | én kolonne per felt i en revisjonstabell | historikken avhenger ikke av fakturaens kolonner, og linjene følger med uten en tabell til |
| Linjene erstattes ved endring | linjer med egen historikk | linjene er gjeldende tilstand; det de var står i revisjonen |
| Avvik beregnes, lagres ikke | lagre et avviksfelt | et lagret avvik kan bli utdatert; forklaringen (`DiscrepancyNote`) lagres |
| `DateOnly` for datoer, `decimal` som eksakt tekst | tidspunkt i UTC | en faktura har datoer, ikke tidspunkt; beløp og kWh mister ingen desimaler |

Reglene ligger i `Domain/PowerInvoiceRules.cs` (ingen lagring), tilstanden i `Domain/PowerInvoice.cs`, og `Domain/PowerInvoiceService.cs` kaller dem. `Infrastructure/Persistence/EfPowerInvoiceRepository.cs` lagrer i én transaksjon. Databasens egne sperrer: unik (leverandørnøkkel, referansenøkkel, dokumenttype) blant fakturaer som ikke er ugyldige, perioden (begge datoer eller ingen, og mangler bare i utkast eller ugyldig faktura), og restriktive fremmednøkler.
