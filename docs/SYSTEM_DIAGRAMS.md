# SameieHub: systemdiagrammer

Tegnet 1. desember 2026 ut fra koden på `main`. Forklaringene til teknologivalgene står i [KODEHODE_TECHNICAL_EXPLANATIONS.md](KODEHODE_TECHNICAL_EXPLANATIONS.md). **Heltrukne** bokser og piler er implementert. Møteadministrasjonen (del 5) finnes på grenen `feature/meeting-management` og er ikke flettet til `main`.

Innhold: [1 Arkitektur](#1-overordnet-systemarkitektur) · [2 Dataflyt](#2-dataflyt-opprette-en-styresak) · [3 Database](#3-databasen-er-diagram) · [4 Brukerflyt](#4-brukerflyt) · [5 Møter](#5-møteadministrasjon) · [6 Windows](#6-windows-oppstart-og-tilgang) · [7 Backup](#7-sikkerhetskopiering-og-gjenoppretting) · [8 Test og CI](#8-testing-og-ci)

---

## 1. Overordnet systemarkitektur

### 1a. Prosjekter og avhengigheter

Pilen betyr «refererer til».

```mermaid
flowchart TD
    Web["SameieHub.Web<br/>Blazor, oppstart, DI"]
    Infra["SameieHub.Infrastructure<br/>EF Core, repositories, backup"]
    Domain["SameieHub.Domain<br/>entiteter, tjenester, interfaces"]
    Tests["SameieHub.Tests<br/>xUnit og bUnit"]

    Web --> Infra
    Web --> Domain
    Infra --> Domain
    Tests --> Web
    Tests --> Infra
    Tests --> Domain
```

### 1b. Fra nettleser til databasefil

```mermaid
flowchart TD
    B["Nettleser"] <-->|Blazor-forbindelse| C["Razor-komponenter<br/>(Web)"]
    C --> S["Tjenester<br/>(Domain)"]
    S --> I["Interface<br/>(Domain)"]
    R["Ef...Repository<br/>(Infrastructure)"] -.implementerer.-> I
    S -->|kaller via interfacet| R
    R --> EF["EF Core<br/>SameieHubDbContext"]
    EF --> DB[("SQLite<br/>sameiehub.db")]
```

- **Viser:** fire prosjekter og hvor databasen ligger.
- **Hvorfor:** reglene (`Domain`) skal ikke avhenge av database eller nettleser. `DependencyDirectionTests` håndhever det.
- **Filer:** `SameieHub.slnx`, de fire `.csproj`, `ServiceCollectionExtensions.cs`, `Hosting/WebAppSetup.cs`, `SameieHubDbContext.cs`.
- **Slik forklarer jeg det:** «Alle avhengigheter peker innover mot domenet. Domenet beskriver hva det trenger med interfaces, og infrastrukturen oppfyller dem.»

---

## 2. Dataflyt: opprette en styresak

### 2a. Vellykket lagring

```mermaid
sequenceDiagram
    participant F as BoardCaseForm
    participant S as BoardCaseService
    participant E as BoardCase
    participant R as EfBoardCaseRepository
    participant DB as SQLite

    F->>F: sjekk [Required]
    F->>S: RegisterAsync
    S->>S: sjekk boenheten
    S->>E: new BoardCase
    E->>E: valider alt
    S->>R: AddAsync
    R->>DB: INSERT
    DB-->>R: ny Id
    R-->>S: ferdig
    S-->>F: lagret sak
    F->>F: gå til detaljsiden
```

Brukeren trykker «Lagre» i `BoardCaseForm`. Skjemaet kaller `OnSave`, som er `BoardCaseCreate.RegisterAsync`; den kaller `BoardCaseService.RegisterAsync` og går til `/styresaker/{id}` etterpå. Tjenesten sjekker boenheten i `EnsureHousingUnitCanBeLinkedAsync`, entiteten validerer i `UpdateDetails`, og repositoryet lagrer med `SaveChangesAsync`.

### 2b. Valideringsfeil

```mermaid
sequenceDiagram
    actor U as Bruker
    participant F as BoardCaseForm
    participant S as BoardCaseService
    participant E as BoardCase

    U->>F: Trykker «Lagre»
    F->>S: RegisterAsync (via OnSave)
    S->>E: new BoardCase(details, nå)
    E--xS: ArgumentException, ParamName = "Description"
    S--xF: unntaket går videre
    F->>F: BoardCaseFieldMessages.TryGet
    F-->>U: norsk melding ved feltet
    Note over F,E: Ingenting er lagret. Det brukeren skrev, står igjen.
```

- **Viser:** hele veien ned og feilveien opp.
- **Hvorfor:** domenet er sannheten om reglene; UI oversetter bare feilen til norsk.
- **Filer:** `BoardCaseForm.razor`, `BoardCaseCreate.razor`, `BoardCaseService.cs`, `BoardCase.cs`, `EfBoardCaseRepository.cs`, `BoardCaseFieldMessages.cs`.
- **Slik forklarer jeg det:** «Skjemaet sjekker det enkle. Entiteten sjekker alt. Feilen kommer tilbake som et unntak med navnet på feltet.»

---

## 3. Databasen (ER-diagram)

Alle fremmednøkler er `ON DELETE RESTRICT`: en rad kan ikke slettes så lenge noe peker på den. `|o` betyr at koblingen er valgfri.

### 3a. Boenheter, styresaker og oppgaver

```mermaid
erDiagram
    HousingUnits |o--o{ BoardCases : HousingUnitId
    HousingUnits |o--o{ TaskItems : HousingUnitId
    BoardCases |o--o{ TaskItems : BoardCaseId

    HousingUnits {
        int Id PK
        text Address
        int IsActive
    }
    BoardCases {
        int Id PK
        text Title
        text Status
        text MeetingDate
        text Decision
        int HousingUnitId FK
    }
    TaskItems {
        int Id PK
        text Title
        text Status
        int HousingUnitId FK
        int BoardCaseId FK
    }
```

### 3b. Elbillading

```mermaid
erDiagram
    ChargingFacilities ||--o{ EvChargers : ChargingFacilityId
    ChargingFacilities ||--o{ Meters : ChargingFacilityId
    HousingUnits ||--o| EvChargers : HousingUnitId
    EvChargers |o--o| Meters : EvChargerId
    Meters ||--o{ MeterReadings : MeterId

    EvChargers {
        int Id PK
        int HousingUnitId FK "unik"
    }
    Meters {
        int Id PK
        text Kind "Main eller Sub"
        int EvChargerId FK "unik"
    }
    MeterReadings {
        int Id PK
        int MeterId FK
        text ReadAt "unik per måler"
        text Kwh
    }
```

Møtetabellene vises i [5d](#5d-datamodell).

Databasen har i tillegg egne regler: bare ett ladeanlegg (`CHECK Id = 1`), bare én hovedmåler per anlegg, en undermåler må ha lader og skap 1 eller 2, og kWh kan ikke være negativ. Tabellene viser bare utvalgte kolonner.

- **Hvorfor:** historikk skal aldri forsvinne stille.
- **Filer:** `SameieHubDbContext.cs` (`ConfigureBoardCase`, `ConfigureTaskItem`, `ConfigureCharging`), `Persistence/Migrations/`.
- **Slik forklarer jeg det:** «En boenhet med oppgaver kan ikke slettes. Brukeren kan deaktivere den i stedet.»

---

## 4. Brukerflyt

### 4a. Menyen

```mermaid
flowchart LR
    M["Sidemeny"] --> O["Oversikt /"]
    M --> S["Styresaker"]
    M --> P["Møter"]
    M --> T["Oppgaver"]
    M --> H["Boenheter"]
    M --> E["Elbillading"]
    M --> K["Sikkerhetskopi"]
    M --> A["Om SameieHub"]
    M -->|bare Windows-versjonen| X(["Avslutt SameieHub"])
```

### 4b. Opprette, redigere og slette (likt mønster)

```mermaid
flowchart TD
    L["Liste"] -->|Ny| N["Skjema: ny"]
    N -->|Lagre| D["Detaljside"]
    L -->|velg| D
    D -->|Rediger| R["Skjema: rediger"]
    R -->|Lagre endringer| D
    D -->|Slett| Q{"Bekreft?"}
    Q -->|Avbryt| D
    Q -->|Ja, ingen koblinger| L
    Q -->|Ja, men noe peker hit| F["Melding: kan ikke slettes"]
    F --> D
```

### 4c. Navigasjon mellom modulene

```mermaid
flowchart TD
    BE["Boenhet"] -->|Ny styresak| SN["Ny styresak"]
    BE -->|Ny oppgave| ON["Ny oppgave"]
    SD["Styresak"] -->|Ny oppgave| ON
    SD --> OD["Oppgave"]
    SD --> BE
    OD --> SD
    MD["Møte"] -->|agendapunkt og vedtak| SD
    MD -->|oppfølging av vedtak| OD
```

- **Hvorfor:** samme mønster overalt gjør programmet lett å lære. Adressene forhåndsvelger koblingen (`/oppgaver/ny?styresak=…`).
- **Filer:** `Layout/NavMenu.razor`, sidene under `Components/Pages/`.
- **Slik forklarer jeg det:** «Lærer du én modul, kan du de andre.»

---

## 5. Møteadministrasjon

Implementert på `feature/meeting-management`. Statusreglene (`MeetingStatusRules`, 44 testtilfeller, commit `73240b1`) er min del; resten er generert av Claude. Kilde: [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md).

### 5a. Statusoverganger (implementert: min del)

```mermaid
stateDiagram-v2
    [*] --> Planlagt
    Planlagt --> Gjennomført
    Planlagt --> Avlyst
    Gjennomført --> Planlagt : feilregistrert
    Gjennomført --> Godkjent
    Godkjent --> Gjennomført : gjenåpning
    Avlyst --> Planlagt : angre avlysning
    note right of Godkjent : Låst. Referatversjon bevares.
    note left of Avlyst : Låst.
```

I koden heter statusene `Planned`, `Held`, `Approved` og `Cancelled`.

### 5b. Innholdet i et møte

```mermaid
flowchart TD
    Mt["Møte"] --> Ag["Agendapunkter<br/>Ikke behandlet, Behandlet, Utsatt"]
    Mt --> De["Deltakere<br/>rolle, fremmøte, stemmerett"]
    Mt --> Re["Samlet referat"]
    Ag --> Pr["Referat per punkt"]
    Ag --> Ve["Forslag og vedtak<br/>resultat og stemmetall"]
    Ve -.valgfritt.-> Sa["Styresak"]
    Ve -.oppfølging.-> Op["Oppgave"]
```

### 5c. Godkjenning, låsing og gjenåpning

```mermaid
sequenceDiagram
    actor U as Bruker
    participant M as Møtet
    participant V as Referatversjoner

    U->>M: Godkjenn
    M->>M: MeetingStatusRules sjekker overgangen
    M->>V: lagre versjon 1
    Note over M: Endringer nektes (låst)
    U->>M: Gjenåpne (bekreft)
    Note over M: Kan redigeres igjen
    U->>M: Godkjenn på nytt
    M->>V: lagre versjon 2, versjon 1 beholdes
```

### 5d. Datamodell

```mermaid
erDiagram
    Meetings ||--o{ AgendaItems : har
    Meetings ||--o{ MeetingAttendees : har
    Meetings ||--o{ MeetingMinutesVersions : har
    AgendaItems ||--o{ MeetingDecisions : har
    BoardCases |o--o{ AgendaItems : har
    BoardCases |o--o{ MeetingDecisions : har
    MeetingDecisions ||--o{ DecisionFollowUps : har
    TaskItems ||--o| DecisionFollowUps : har
```

- **Hvorfor:** bare nye tabeller, så eksisterende data røres ikke. Dagens møtedato og vedtak på styresaker beholdes.
- **Filer:** `src/SameieHub.Domain/MeetingStatusRules.cs`, `tests/SameieHub.Tests/Domain/MeetingStatusRulesTests.cs`, `MeetingService.cs`, `EfMeetingRepository.cs`, `Components/Pages/Meetings/`.
- **Slik forklarer jeg det:** «Statusreglene har jeg arbeidet med selv, med veiledning. Resten av møtemodulen har Claude laget etter mine krav, og den bruker reglene mine.»

---

## 6. Windows-oppstart og tilgang

Gjelder den installerte versjonen. `dotnet run` har verken engangskode eller instanssperre.

### 6a. Oppstart

```mermaid
flowchart TD
    St["SameieHub.exe starter"] --> L{"Får instanssperren?"}
    L -->|Nei| Op["Be programmet som kjører<br/>åpne en ny fane, avslutt"]
    L -->|Ja| Re["Gjennomfør ventende gjenoppretting"]
    Re --> Db["Kontroller databaseversjon,<br/>kopi før migrering, migrer"]
    Db -->|feil| Msg["Norsk feilmelding, stopp"]
    Db --> Srv["Start server på 127.0.0.1<br/>tilfeldig port"]
    Srv --> Chk{"Bare 127.0.0.1?"}
    Chk -->|Nei| Msg
    Chk -->|Ja| Br["Åpne nettleseren"]
```

### 6b. Engangskode og sesjon

```mermaid
sequenceDiagram
    participant P as Programmet
    participant B as Nettleser

    P->>P: lag engangskode (60 sekunder)
    P->>B: åpne /start#kode
    B->>P: POST /start med koden
    P-->>B: cookie (HttpOnly, SameSite=Strict, 8 timer)
    B->>P: sider og Blazor-forbindelse med cookie
    Note over P: Uten gyldig cookie: 403
```

**Åpne sider:** `SessionCircuitHandler` kontrollerer for hver melding at sesjonen som åpnet forbindelsen, fortsatt er gyldig. Er den utløpt, avvises meldingen og siden lastes på nytt, som gir «Ingen tilgang». Det siden allerede viser, blir stående til neste handling.

### 6c. Avslutning og omstart

```mermaid
sequenceDiagram
    actor U as Bruker
    participant S as ShutdownService
    participant A as Programmet
    participant N as Nytt program

    U->>S: «Avslutt» eller «Avslutt og start på nytt»
    S-->>U: melding på alle åpne sider
    S->>A: StopApplication etter 1,5 sekunder
    A->>A: lukk database, frigi instanssperren
    opt Omstart
        A->>N: start SameieHub.exe
        N->>N: vent til det gamle er borte
        N->>N: vanlig oppstart (6a)
    end
```

- **Filer:** `Program.cs`, `Hosting/WindowsHost.cs`, `WindowsStartup.cs`, `InstanceLock.cs`, `AccessSession.cs`, `AccessGuardMiddleware.cs`, `ShutdownService.cs`, `RestartLaunch.cs`.
- **Slik forklarer jeg det:** «Programmet er en lokal webserver. Bare nettleseren det selv åpner, får tilgang.»

---

## 7. Sikkerhetskopiering og gjenoppretting

### 7a. Lage sikkerhetskopi

```mermaid
flowchart LR
    K["Knappen på<br/>Sikkerhetskopi-siden"] --> T["BackupTransfer"]
    T --> C["SqliteDatabaseBackup<br/>SQLites online-backup"]
    C --> V{"Kontroll av kopien"}
    V -->|feil| X["Kopien slettes,<br/>melding"]
    V -->|ok| D["Filen sendes<br/>til nettleseren"]
```

### 7b. Klargjøre gjenoppretting (ingenting endres ennå)

```mermaid
flowchart TD
    U["Last opp en kopi"] --> I{"Kontroll"}
    I -->|ugyldig, fremmed<br/>eller nyere| A["Avvist, ingenting endret"]
    I -->|gyldig| W["Arbeidskopi i restore-mappen"]
    W --> O{"Eldre versjon?"}
    O -->|ja| M["Oppgrader arbeidskopien"]
    O -->|nei| H["Kontroller og lagre sjekksum"]
    M --> H
    H --> P["Venter på omstart<br/>(kan avbrytes)"]
```

### 7c. Gjennomføring ved neste oppstart

```mermaid
flowchart TD
    S["ApplyPendingRestore"] --> J["Skriv journal"]
    J --> F["Flytt gammel database til<br/>restore/before-restore-..."]
    F --> N["Sett den nye på plass"]
    N -->|ok| OK["Fjern journalen,<br/>vis resultat på forsiden"]
    N -->|feil| R["Rull tilbake til den gamle"]
    R -->|kan ikke bekreftes| U["Uavklart: programmet stopper,<br/>ingen ny database lages"]
```

- **Hvorfor:** en database byttes aldri mens den er i bruk, den gamle slettes ikke, og en avbrutt gjenoppretting oppdages ved neste start.
- **Filer:** `BackupPage.razor`, `Backup/BackupTransfer.cs`, `Backup/SqliteDatabaseBackup.cs`, `Backup/DatabaseBackupValidator.cs`, `Restore/SqliteDatabaseRestore.cs`, `Restore/BackupFileInspector.cs`.
- **Slik forklarer jeg det:** «Først klargjør vi og kontrollerer. Byttet skjer ved oppstart, med mulighet til å angre.»

---

## 8. Testing og CI

### 8a. Testtypene

```mermaid
flowchart LR
    U["Domenetester<br/>fake repositories"] --> D["Domain"]
    I["Integrasjonstester<br/>ekte SQLite i temp-mappe"] --> Inf["Infrastructure"]
    B["bUnit<br/>komponenter uten nettleser"] --> W["Web"]
    O["Oppstart og tilgang<br/>ekte server på loopback"] --> W
    A["Arkitekturtest"] --> D
```

Antall per 1. desember 2026 på møtegrenen: domene 721, infrastruktur 372, web 513, oppstart 239, arkitektur 2, totalt 1847 (1733 på `main`).

### 8b. GitHub Actions

```mermaid
flowchart TD
    P["Push til main<br/>eller pull request"] --> BT["build-and-test"]
    BT --> WP["windows-package<br/>publiser og røyktest"]
    BT --> WI["windows-installer<br/>installer, oppdater, avinstaller,<br/>avbrutt oppdatering"]
    H["Startet for hånd<br/>eller tag v*"] --> RB["release-build<br/>bygger og tester, publiserer ikke"]
```

- **Hvorfor:** testene på flere nivåer finner ulike feil, og CI kjører dem på en ren GitHub-maskin.
- **Filer:** `tests/SameieHub.Tests/`, `.github/workflows/ci.yml`, `release-build.yml`, `scripts/Test-WindowsPackage.ps1`, `Test-Installer.ps1`, `Test-InterruptedUpdate.ps1`.
- **Slik forklarer jeg det:** «Hver endring bygges og testes automatisk, også selve installasjonsfilen.»
