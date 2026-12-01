# SameieHub: teknisk forklaringsguide for Kodehode

Skrevet 1. desember 2026 ut fra koden på `main`. Målet er at du skal kunne **forklare** teknologiene og valgene, ikke lære svar utenat. Les koden som det vises til, og si det med egne ord. Diagrammene står i [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md).

## Slik leser du begrunnelsene

| Merke | Betyr |
|---|---|
| **[Dokumentert]** | Begrunnelsen står allerede skrevet i prosjektet (kilden er oppgitt) |
| **[Utledet]** | Faglig begrunnelse som følger av koden og arkitekturen. Det er **ikke** en påstand om hva noen tenkte da valget ble gjort |
| **[Mulig alternativ]** | Noe man kunne valgt. Det sies **ikke** at det ble vurdert, med mindre det står |

> **Ærlighet først.** Nesten all kode, alle tester og all dokumentasjon er skrevet av Claude Code (AI). Se del 24. Si aldri «jeg skrev» om noe du ikke har skrevet. Si heller «løsningen gjør», «prosjektet bruker» og «jeg bestemte» når det er sant.

**Statusmerknad:** `DESIGN_DECISIONS.md`, `PRESENTATION_GUIDE.md` og `MY_CONTRIBUTIONS.md` ble skrevet før backup, gjenoppretting og Windows-versjonen var ferdige. Utsagn der om at de «ikke er laget» er utdaterte.

---

## 1. C# og .NET 10

- **Hva:** C# er et sterkt typet, objektorientert språk. .NET er kjøretiden og bibliotekene. Prosjektet retter seg mot `net10.0`.
- **Hvorfor:** **[Dokumentert]** `CLAUDE.md` og `DESIGN_DECISIONS.md` 1: stakken er valgt, og prosjektet er en Kodehode-innlevering der eieren lærer C#/.NET.
- **[Mulig alternativ]** Java, Python eller JavaScript/Node.
- **Fordeler:** feil fanges ved bygging; språk, web, database og test henger sammen. **Ulemper:** programmet trenger .NET-kjøretiden, derfor publiseres det *self-contained* (ca. 125 MB mappe, 40 MB installasjonsfil).
- **I koden:** alle `.csproj`; `<Nullable>enable</Nullable>`.
- **Muntlig:** «Jeg valgte C#/.NET fordi det er det jeg lærer, og alt fra database til nettleser kan skrives i samme språk.»
- **Spørsmål:** *Hva er forskjellen på kompilering og kjøring i .NET?* C# kompileres til mellomkode (IL), som kjøretiden (CLR) oversetter til maskinkode når programmet kjører.

## 2. OOP: klasser, objekter, konstruktører, innkapsling og interfaces

- **Hva:** en **klasse** er en oppskrift, et **objekt** en forekomst. En **konstruktør** lager et gyldig objekt. **Innkapsling** skjuler tilstanden bak metoder med regler. Et **interface** er en kontrakt uten implementasjon.
- **Hvorfor:** **[Dokumentert]** (`DESIGN_DECISIONS.md` 6 og 9): reglene skal gjelde uansett hvem som oppretter dataene, og tjenester skal kunne testes uten database.
- **[Mulig alternativ]** «Anemiske» dataklasser med reglene i tjenester eller i UI.
- **Fordeler:** ett sted per regel. **Ulemper:** mer kode enn rene dataklasser.
- **I koden:** `BoardCase` (konstruktør, `UpdateDetails`, `ChangeStatus`); `IBoardCaseRepository` implementeres av `EfBoardCaseRepository` og `FakeBoardCaseRepository`.
- **Muntlig:** «Man kan ikke lage en styresak uten tittel, fordi konstruktøren kaller `UpdateDetails`, som validerer.»
- **Spørsmål:** *Hvorfor har `BoardCase` en privat, tom konstruktør?* EF Core trenger den for å bygge objektet fra databasen; ingen andre kan bruke den.

## 3. `public`, `private`, properties, `get` og `set`

- **Hva:** tilgangsmodifikatorer bestemmer hvem som ser et medlem. En **property** er et felt med kontrollert lesing (`get`) og skriving (`set`/`init`).
- **Hvorfor:** **[Utledet]** `public string Title { get; private set; }` lar alle lese, men bare entiteten endre.
- **I koden:** alle entiteter; `internal` brukes for hjelpeklasser som bare `Domain` skal se (`TextRules`), og for `Hosting/` i `Web` (testprosjektet får tilgang med `InternalsVisibleTo`).
- **[Mulig alternativ]** offentlige `set` (enklere, men da kan hvem som helst lage ugyldige objekter).
- **Muntlig:** «`private set` gjør at status bare kan endres gjennom `ChangeStatus`, som sjekker regelen.»
- **Spørsmål:** *Forskjellen på `set` og `init`?* `init` kan bare settes når objektet lages (brukt i `BoardCaseDetails`).

## 4. `enum`, `record`, nullable typer og unntak

- **`enum`:** fast sett med verdier (`BoardCaseStatus`). Lagres som **tekst** i databasen (`HasConversion<string>`), så rekkefølgen kan endres uten å ødelegge data. `Enum.IsDefined` fanger ugyldige tall.
- **`record`:** dataobjekt med verdisammenligning og `with`-kopiering. `BoardCaseDetails` er «det brukeren kan redigere».
- **Nullable:** `int? HousingUnitId` kan mangle, og `null` betyr «hele sameiet». Kompilatoren advarer ved usikker bruk.
- **Unntak:** `ArgumentException` (ugyldig verdi, `ParamName` = egenskapen), `InvalidOperationException` (feil tilstand), `KeyNotFoundException` (finnes ikke), egne `BoardCaseInUseException` / `HousingUnitInUseException` (sletting blokkert), `DatabaseBackupException` / `DatabaseRestoreException` med en årsakskode.
- **[Utledet]** presise unntakstyper gjør at UI kan gi riktig norsk melding. **[Mulig alternativ]** returnere et resultatobjekt i stedet for å kaste.
- **Spørsmål:** *Når skal man fange et unntak?* Når man kan gjøre noe nyttig med det (vise melding, rydde opp). `CLAUDE.md` forbyr tomme `catch`.

## 5. `async`, `await`, `Task` og `Task<T>`

- **Hva:** en `Task` er et arbeid som fullføres senere; `Task<T>` gir et resultat. `await` venter uten å blokkere tråden.
- **Hvorfor:** **[Dokumentert]** `CLAUDE.md`: async/await for I/O. **[Utledet]** Blazor Server deler tråder mellom forbindelser, så blokkering gir treg respons.
- **I koden:** alle repository-metoder; `BoardCaseService.RegisterAsync`. Metoder som bare videresender, returnerer `Task` uten `async` (`GetByIdAsync`).
- **Unngå:** `.Result` og `.Wait()` (kan gi vranglås og skjuler unntak).
- **Muntlig:** «Mens databasen jobber, kan serveren gjøre andre ting.»
- **Spørsmål:** *Er `async` det samme som flere tråder?* Nei. Det handler om å ikke holde en tråd opptatt mens man venter.

## 6. Blazor Server og komponenter

- **Hva:** brukergrensesnitt skrevet i Razor (HTML + C#). Koden kjører på serveren, og endringer sendes til nettleseren over en vedvarende forbindelse (en «krets»).
- **Hvorfor:** **[Dokumentert]** (`ARCHITECTURE.md`, «Beslutninger»; alternativene WebAssembly og MAUI/WPF): «Én lokal prosess, ingen API, enklest å pakke».
- **Fordeler:** komponentene kan bruke tjenestene direkte; testbar med bUnit. **Ulemper:** krever forbindelsen (brytes den, vises gjenkoblingsdialogen); programmet er en lokal webserver; et kjent hull om sesjonsutløp (del 22).
- **I koden:** `Components/Pages/BoardCases/BoardCaseCreate.razor`, `BoardCaseForm.razor`; `[Parameter]`, `[SupplyParameterFromQuery]`, `OnInitializedAsync`, `EditForm`; `App.razor` bruker interaktiv rendering **uten prerender**.
- **Muntlig:** «Når du klikker, sendes klikket til serveren, C#-koden kjører, og bare det som endret seg på siden oppdateres.»
- **Spørsmål:** *Hva er forskjellen på Blazor Server og WebAssembly?* Server kjører koden på serveren; WebAssembly kjører den i nettleseren og ville trengt et API mot databasen.

## 7. SQLite, relasjonsdatabaser, SQL, fremmednøkler og integritet

- **Hva:** en relasjonsdatabase lagrer tabeller med rader; en **primærnøkkel** identifiserer en rad; en **fremmednøkkel** peker til en rad i en annen tabell. SQLite er en database i én fil.
- **Hvorfor:** **[Dokumentert]** (`ARCHITECTURE.md`): alternativer JSON-filer og SQL Server; «Én fil å sikkerhetskopiere, ingen server, relasjoner og migreringer».
- **Skjemaet** (generert av migreringene):

```sql
CREATE TABLE "TaskItems" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_TaskItems" PRIMARY KEY AUTOINCREMENT,
    "Title" TEXT NOT NULL,
    -- ... flere kolonner ...
    "BoardCaseId" INTEGER NULL,
    CONSTRAINT "FK_TaskItems_BoardCases_BoardCaseId"
        FOREIGN KEY ("BoardCaseId") REFERENCES "BoardCases" ("Id") ON DELETE RESTRICT
);
```

- **`RESTRICT`:** en styresak med oppgaver kan ikke slettes. **[Dokumentert]**: «aldri cascade».
- **Integritet utover fremmednøkler:** unike indekser (én lader per boenhet) og `CHECK`-regler (elbillading, i `ConfigureCharging`).
- **Ulemper:** `Foreign Keys=True` må settes i tilkoblingsstrengen; tidssone og tekstlengder håndheves ikke av SQLite.
- **SQL i koden:** EF Core lager SQL-en. Håndskrevet SQL brukes bare der EF ikke passer: kontroll av databasefiler (`DatabaseBackupValidator`: `PRAGMA integrity_check`, `foreign_key_check`) og i tester.
- **Spørsmål:** *Hva gjør `SELECT … FROM BoardCases WHERE Id = 1`?* Henter raden med id 1. EF skriver tilsvarende når `GetByIdAsync` kjører.

## 8. Entity Framework Core, `DbContext` og migreringer

- **Hva:** EF Core oversetter mellom objekter og tabeller. `DbContext` er en arbeidsøkt mot databasen. En **migrering** er en versjonert skjemaendring.
- **Hvorfor:** **[Dokumentert]** `ARCHITECTURE.md`: relasjoner og migreringer; og `IDbContextFactory` fordi en Blazor-forbindelse lever lenge (`AddDbContext` ble forkastet).
- **I koden:** `SameieHubDbContext` (`OnModelCreating`, `ConfigureBoardCase`, `UtcDateTimeConverter`); `EfBoardCaseRepository` lager en kontekst per operasjon; migreringene i `Persistence/Migrations/`, anvendt av `MigrateSameieHubDatabaseAsync`.
- **[Mulig alternativ]** Dapper eller rå SQL (mer kontroll, mer kode, ingen innebygde migreringer).
- **Ulemper:** frakoblede objekter, så `AsNoTracking()` ved lesing og `Update()` ved lagring (skriver alle kolonner).
- **Spørsmål:** *Hva skjer hvis du endrer en gammel migrering?* Databaser som allerede har kjørt den, endres ikke, og historikken stemmer ikke. Lag alltid en ny.

## 9. Domain, Infrastructure, Web og avhengighetsretning

- **Hva:** tre lag pluss tester. `Web → Infrastructure → Domain`; `Domain` kjenner ingen andre.
- **Hvorfor:** **[Dokumentert]** `ARCHITECTURE.md`: «Nok separasjon til å teste regler uten UI/DB, uten overarkitektur».
- **I koden:** prosjektreferansene i `.csproj`; `DependencyDirectionTests` stopper bygget hvis `Domain` får EF Core eller Blazor.
- **[Mulig alternativ]** ett prosjekt (raskere, men regler blandes med UI/EF) eller flere lag (overarkitektur).
- **Muntlig:** «Reglene bestemmer ikke hvor data lagres. Lagringen retter seg etter reglene.»
- **Spørsmål:** *Hvordan kan Domain bruke databasen uten å referere den?* Domain definerer interfacet, Infrastructure implementerer det, og DI kobler dem.

## 10. Repository Pattern og Dependency Injection

- **Repository:** et objekt som skjuler lagringen bak metoder som `AddAsync` og `GetAllAsync`. **[Dokumentert]** `CLAUDE.md`: «Repository Pattern kun når det gir konkret nytte»; her gir det testbarhet.
- **Dependency Injection:** klassen får det den trenger i konstruktøren, og en container lager det. Levetider: `AddScoped` (per forbindelse), `AddSingleton` (hele programmet).
- **I koden:** `ServiceCollectionExtensions.AddSameieHubInfrastructure` og `Hosting/WebAppSetup.AddServices`.
- **[Mulig alternativ]** `DbContext` direkte i tjenestene, eller EF InMemory i testene (håndhever ikke fremmednøkler).
- **Ulemper:** to implementasjoner å vedlikeholde (EF og fake); fakes etterligner ikke SQL.
- **Spørsmål:** *Hvorfor ikke et generisk repository?* Hver entitet har få og ulike behov; en konkret kontrakt er lettere å forstå.

## 11. Tjenester og forretningsregler

- **Hva:** en **tjeneste** utfører et brukstilfelle: henter, sjekker regler mellom objekter, kaller entiteten og lagrer.
- **I koden:** `BoardCaseService.RegisterAsync` sjekker at boenheten finnes og er aktiv (`EnsureHousingUnitCanBeLinkedAsync`), lager `BoardCase` og lagrer. `TimeProvider` gir klokken.
- **Fordeling [Utledet]:** regler om ett objekt i entiteten; regler som trenger flere kilder i tjenesten; visning og tekst i `Web`.
- **Spørsmål:** *Hvorfor ikke regelen i skjemaet?* Da gjelder den bare for det skjemaet. Domenet er sannheten.

## 12. Validering og feilhåndtering

- **Tre lag:** `[Required]` i skjemamodellen (rask tilbakemelding), domenet (sannheten), databasen (siste vern).
- **I koden:** `BoardCaseFormModel`, `BoardCase.NormalizeTitle`, `BoardCaseForm.SaveAsync`, `BoardCaseFieldMessages`.
- **«Alt eller ingenting»:** `UpdateDetails` validerer alle felt før noe tilordnes.
- **Logging:** unntaket logges, aldri skjemaverdiene (personvern, `CLAUDE.md`).
- **[Mulig alternativ]** FluentValidation (ikke tatt inn; ingen nye pakker uten grunn).
- Hele veien tilbake til brukeren er vist i del 25.

## 13. Tester: enhet, integrasjon, bUnit og AAA

| Type | Antall (omtrent) | Eksempel | Beviser |
|---|---|---|---|
| Domene (enhet) | 639 | `BoardCaseTests`, `BoardCaseServiceTests` | regler uten database |
| Infrastruktur (SQLite) | 365 | `BoardCaseRelationTests`, `DatabaseRestoreTests` | ekte database, migreringer, filer |
| Web (bUnit) | 496 | `BoardCaseCreateTests` | komponenter uten nettleser |
| Oppstart og Windows | 231 | `AccessGuardTests` | tilgang, oppstart, avslutning |
| Arkitektur | 2 | `DependencyDirectionTests` | avhengighetsretning |

Totalt 1733 tester (xUnit 2.9.3, bUnit 2.15.2). Antallet viser ikke hvor godt de dekker virkeligheten.

- **AAA:** *Arrange* (klargjør), *Act* (én handling), *Assert* (kontroller).
- **Fake mot mock:** prosjektet bruker håndskrevne **fakes** (`FakeBoardCaseRepository` med `IsFailing`), ingen mock-bibliotek.
- **Spørsmål:** *Hvorfor ikke EF InMemory?* Den håndhever ikke fremmednøkler og oppfører seg ikke som SQLite.

## 14. TDD og testisolasjon

- **TDD:** test først, se den feile av riktig grunn, implementer, grønn, rydd. **[Dokumentert]** `CLAUDE.md`.
- **Isolasjon:** hver SQLite-test får en egen database i en unik midlertidig mappe (`SqliteTestDatabase`); tiden styres av `ManualTimeProvider`; testene rører aldri brukerens database.
- **Ærlig:** at testene finnes, beviser ikke at TDD ble fulgt i hvert tilfelle. AI-agenten skrev dem.
- **Spørsmål:** *Hva er en ustabil («flaky») test?* En som iblant feiler uten at koden er endret. Prosjektet har hatt noen (parallelle tester og delte SQLite-pooler), og de ble rettet.

## 15. Git, grener, pull requests og GitHub Actions

- **Git:** versjonshistorikk. **Commit:** et lagret steg. **Gren:** en egen arbeidslinje. **Pull request:** forslag om å flette en gren, med gjennomgang og CI.
- **I prosjektet:** frem til 1. desember ble alt committet rett på `main` med Conventional Commits (`feat:`, `fix:`, `docs:` …). Møtemodulen lages på `feature/meeting-management` med et utkast til pull request.
- **GitHub Actions** (`.github/workflows/ci.yml`): `build-and-test`, `windows-package` (røyktest av programmet), `windows-installer` (installasjon, oppdatering, avinstallasjon, avbrutt oppdatering). `release-build.yml` bygger utgivelsesfiler uten å publisere. Kjører på `windows-latest`.
- **Spørsmål:** *Hva er CI?* Automatisk bygg og test ved hver endring, så feil oppdages tidlig og ikke bare på din maskin.

## 16. Lokal Windows-distribusjon

- **Hva:** `SameieHub.exe` med .NET-kjøretiden inkludert, installert per bruker med Inno Setup.
- **Hvorfor:** **[Dokumentert]** `CLAUDE.md`: må kunne kjøres uten Visual Studio, SDK og internett. Valg og alternativer (A–C) står i `WINDOWS_DISTRIBUTION_PLAN.md`.
- **I koden:** `Hosting/` (`WindowsHost`, `InstanceLock`, `AccessGuardMiddleware`, `ShutdownService`), `installer/SameieHub.iss`, `scripts/`.
- **Ulemper:** stor nedlasting, usignert (SmartScreen kan advare), synlig konsollvindu.
- **Status:** klar for intern testing, **ikke** prøvd på en ren maskin (`RELEASE_CHECKLIST.md`).

## 17. Sikkerhet

- **Tiltak:** lytter bare på `127.0.0.1`; engangskode → sesjonscookie (`HttpOnly`, `SameSite=Strict`); vakten står først i pipelinen og sjekker `Origin` og `Sec-Fetch-Site`; named pipe bare for samme Windows-bruker; ingen personopplysninger i logger; ingen innlogging.
- **Hvorfor:** **[Dokumentert]** `WINDOWS_DISTRIBUTION_PLAN.md` (D4: engangskode og cookie før distribusjon).
- **Kjente begrensninger (si dem selv):** databasen er ikke kryptert; et annet program som samme bruker kan lese den; en åpen forbindelse beholder tilgang etter at sesjonen (8 timer) er utløpt; cookien er uten `Secure` (bare http lokalt); filen er usignert.
- **Spørsmål:** *Hvorfor holder det ikke med 127.0.0.1?* En annen nettside i nettleseren eller et annet program på maskinen kan også nå en lokal port.

## 18. Backup og gjenoppretting

- **Backup:** `SqliteDatabaseBackup.CreateBackupAsync` bruker SQLites egen online-backup (konsistent kopi mens programmet kjører), kontrollerer kopien og overskriver aldri en eksisterende fil.
- **Gjenoppretting:** `SqliteDatabaseRestore.PrepareAsync` kontrollerer og klargjør (oppgraderer en eldre kopi), men rører ikke databasen. `ApplyPendingRestore` kjører ved **neste oppstart**, flytter den gamle databasen til `restore\before-restore-…`, setter den nye på plass, og har en journal med sjekksummer så en avbrutt gjenoppretting kan fullføres eller angres.
- **Hvorfor [Utledet]:** å bytte en databasefil mens den er åpen er farlig; å gjøre det ved oppstart er trygt.
- **[Mulig alternativ]** kopiere filen direkte (kan gi en ufullstendig kopi med WAL), eller eksport til tekst.
- **Ulempe:** krever omstart; backupfilen er ukryptert.

## 19. Møteadministrasjonens datamodell og statusregler (planlagt)

**Ikke implementert ennå.** Krav og modell: [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md). Statusregler (studentens del): [MEETING_STUDENT_TASK.md](MEETING_STUDENT_TASK.md).

- Statuser: Planlagt → Gjennomført → Godkjent, og Avlyst. Godkjente møter er låst til de gjenåpnes; hver godkjenning lagrer en referatversjon.
- Nye tabeller bare som **tillegg**; dagens `MeetingDate` og vedtak på styresaker beholdes.
- **Hvorfor egne reglersklasse [Utledet]:** statusreglene har ingen tilstand og kan testes helt alene.

## 20. Teknisk gjeld og kjente begrensninger

| Område | Begrensning |
|---|---|
| Tilgang | en etablert forbindelse følger ikke sesjonsutløp (utredet i `WINDOWS_ACCEPTANCE_REPORT.md`, ikke løst) |
| Data | ukryptert database og backup; ingen endringshistorikk |
| Bruk | én bruker; ingen samtidighetskontroll ved to faner |
| Kode | noe gjentakelse (`…FormModel`, `ToDetails`, egne valideringshjelpere i `BoardCase` ved siden av `TextRules`) |
| Distribusjon | usignert; ren maskin, annen Windows-bruker og Firefox ikke testet |
| Dokumentasjon | enkelte eldre dokumenter er utdaterte (se statusmerknaden øverst) |

Teknisk gjeld er snarveier man bør betale tilbake senere. Å kunne nevne den viser forståelse.

## 21. AI-bruk og dokumentasjon av bidrag

- Claude Code har implementert programmet; ChatGPT er brukt til planlegging, gjennomgang og veiledning (`MY_CONTRIBUTIONS.md`).
- Commits med AI-bidrag har linjen `Co-Authored-By`. 108 av 110 commits før 1. desember hadde den; de to uten er de aller første filene som ble opprettet.
- **Det finnes per i dag ingen produksjonskode skrevet av prosjekteieren.** Det endres når statusreglene for møter er skrevet (`CLAUDE.md`, «Opphav til kode»).
- Eierens bidrag etter egne dokumenter: idé, behov, krav, domenekunnskap (blant annet det fysiske ladeanlegget), prioriteringer, godkjenninger, praktisk testing.

## 22. Hvis læreren spør om det du ikke vet

Si: «Det må jeg se i koden», åpne filen og les. Eller «Det vet jeg ikke sikkert, men jeg tror … fordi …». Det er bedre enn å gjette selvsikkert.

---

## 23. Komplett dataflyt: opprette en styresak

1. Brukeren fyller ut skjemaet på `/styresaker/ny` og trykker **Lagre** (`BoardCaseForm.razor`).
2. `EditForm` validerer `[Required]` på `BoardCaseFormModel.Title`. Feiler det, vises meldingen ved feltet og ingenting sendes videre.
3. `BoardCaseForm.SaveAsync` setter `_isSaving` (vern mot dobbeltklikk) og kaller `OnSave(_model.ToDetails())`.
4. `OnSave` er `BoardCaseCreate.RegisterAsync`, som kaller `BoardCaseService.RegisterAsync(details)`.
5. Tjenesten kaller `EnsureHousingUnitCanBeLinkedAsync` (via `IHousingUnitRepository`).
6. `new BoardCase(details, GetUtcNow())` kjører konstruktøren → `UpdateDetails` normaliserer og validerer alle felt.
7. `IBoardCaseRepository.AddAsync` → `EfBoardCaseRepository.AddAsync`: ny `DbContext`, `context.BoardCases.Add`, `SaveChangesAsync`.
8. EF Core sender `INSERT` til SQLite; id-en settes på objektet.
9. Siden navigerer til `/styresaker/{id}?status=opprettet`, og detaljsiden viser «Styresaken er registrert».

**Når noe er galt:** har brukeren skrevet en for lang beskrivelse, kaster `NormalizeOptionalText` `ArgumentException` med `ParamName = "Description"`. Unntaket går opp gjennom tjenesten og siden til `BoardCaseForm.SaveAsync`, som fanger det, slår opp den norske teksten i `BoardCaseFieldMessages` og viser den ved feltet (`ValidationMessageStore`). Ingenting er lagret, og alt brukeren skrev står igjen. En databasefeil gir en generell melding, og bare unntaket logges.

Sekvensdiagrammet står i [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md), diagram 2.

---

## 24. Hva du selv har skrevet (oppdater før innlevering)

**Per 1. desember 2026: ingen C#-kode i programmet.** Når møtereglene er skrevet og committet av deg, kan du si:

> «Jeg har selv skrevet `MeetingStatusRules` og testene i `MeetingStatusRulesTests`: reglene for hvilke statusoverganger et møte kan ha, og vernet mot å endre godkjente møter. Resten av programmet er skrevet av Claude Code etter krav og godkjenninger fra meg, og ChatGPT har veiledet.»

Si det **bare** hvis det er sant. Brukte du kopiert kode fra ChatGPT, nevn det. Fyll ut:

- Filer jeg skrev: …
- Commit(s): …
- Det jeg fikk hjelp til: …

---

## 25. Beslutningsoversikt

| Beslutning | Dokumentert begrunnelse | Utledet faglig begrunnelse | Mulig alternativ |
|---|---|---|---|
| Blazor Server | én lokal prosess, ingen API | direkte bruk av tjenester | WebAssembly, WPF, MAUI (nevnt som alternativer i `ARCHITECTURE.md`) |
| SQLite + EF Core | én fil, ingen server, migreringer | god nok for én bruker | JSON, SQL Server (nevnt) |
| Tre lag + tester | nok separasjon til å teste regler | endringer holdes lokalt | ett prosjekt (nevnt) |
| Repositories | interfaces når fakes gir testverdi | Domain uten EF | `DbContext` direkte |
| `IDbContextFactory` | scoped kontekst varer hele kretsen | unngår utdaterte data | scoped `DbContext` (nevnt, forkastet) |
| `RESTRICT` | aldri cascade | data slettes aldri stille | cascade, set null, myk sletting |
| Regler i entiteter | validering ved systemgrenser | ett sted per regel | DataAnnotations, FluentValidation |
| UTC + `DateOnly` | sommertid og norsk dato | entydig lagring | lokal tid, `DateTimeOffset` |
| Tekst-enum i databasen | lesbar database, tåler omrekkefølge (`ARCHITECTURE.md`) | samme | tall, fritekst (nevnt) |
| Fakes, ikke mock-bibliotek | enhetstester med fake repositories | lesbare tester | Moq o.l. |
| Backup med SQLites API | konsistent øyeblikksbilde, aldri `File.Copy` på aktiv database (`ARCHITECTURE.md`) | samme | filkopi (nevnt, forkastet) |
| Gjenoppretting ved oppstart | `ARCHITECTURE.md`/M5 | filen er ikke i bruk | bytte mens programmet kjører |
| Self-contained + Inno Setup | uten SDK/internett; plan med alternativer | enkel for brukeren | MSIX, MSI, bare zip |
| Engangskode og cookie | D4 før distribusjon | uten innlogging | passord, ingen vern |
| Studenten skriver statusregler | tidsbegrenset unntak i `CLAUDE.md` | en reell, avgrenset del | hele modulen selv eller bare AI |

Alternativer i siste kolonne er **ikke** påstander om at de ble vurdert, unntatt der det står.

---

## 26. Øvingsspørsmål med svar

### Grunnleggende

1. **Hva gjør SameieHub?** Holder orden på boenheter, styresaker, oppgaver og elbillading for et lite sameie, lokalt på én PC.
2. **Hva er forskjellen på klasse og objekt?** Klassen beskriver; objektet er en konkret forekomst, f.eks. én bestemt styresak.
3. **Hva er en property?** Et felt med kontrollert lesing og skriving (`get`, `set`).
4. **Hvorfor `private set`?** Så verdien bare endres gjennom metoder med regler.
5. **Hva er en `enum`?** Et fast sett med navngitte verdier, f.eks. `BoardCaseStatus`.
6. **Hva betyr `int?`?** Tallet kan mangle (`null`).
7. **Hva er et interface?** En kontrakt: hvilke metoder noen tilbyr, ikke hvordan.
8. **Hva er `async`/`await`?** Venting på I/O uten å blokkere.
9. **Hva er en primærnøkkel og en fremmednøkkel?** Identifikator for en rad, og en peker til en rad i en annen tabell.
10. **Hva er en migrering?** En versjonert endring av databaseskjemaet.

### Middels

11. **Hvorfor tre prosjekter?** Reglene kan testes uten database og nettleser, og tekniske valg sprer seg ikke inn i reglene.
12. **Hvordan fungerer Dependency Injection her?** Containeren lager `EfBoardCaseRepository` når noen ber om `IBoardCaseRepository`, og gir det til tjenesten.
13. **Hvorfor en ny `DbContext` per operasjon?** En Blazor-forbindelse lever lenge; en gammel kontekst gir utdaterte data og samtidighetsproblemer.
14. **Hva gjør `AsNoTracking`?** Leser uten endringssporing; riktig når konteksten kastes med en gang.
15. **Hva skjer ved sletting av en boenhet med oppgaver?** Databasen nekter (`RESTRICT`), repositoryet oversetter til `HousingUnitInUseException`, og brukeren får en forklaring.
16. **Hvor valideres data?** Skjema, domene og database; domenet er sannheten.
17. **Hvorfor `TimeProvider`?** Så tester kan styre klokken.
18. **Hva tester bUnit?** Komponenter og hendelser uten nettleser.
19. **Hvorfor lagre tid i UTC?** Entydig; norsk tid vises ved behov, også gjennom sommertidsskifter.
20. **Hva gjør CI?** Bygger og tester hver endring på en ren GitHub-maskin.

### Utfordrende

21. **Hvordan unngår dere at domenet avhenger av EF Core?** Interfacet ligger i Domain, implementasjonen i Infrastructure, og en test håndhever retningen.
22. **Hvorfor bruker dere ikke cascade?** Det sletter data stille. Unntaket i møteplanen gjelder bare en koblingsrad.
23. **Hvordan er en gjenoppretting trygg hvis strømmen går midt i?** En journal skrives før filer flyttes, med sjekksummer. Ved neste oppstart fullføres eller angres det; er tilstanden uklar, stopper programmet uten å lage en ny database.
24. **Hva er svakheten ved tilgangsvernet?** Sesjonen kontrolleres når forbindelsen opprettes, ikke for hver melding. En fullstendig retting må binde forbindelsen til sesjonen.
25. **Hvorfor ikke bare stole på 127.0.0.1?** Andre nettsider og programmer på maskinen kan nå porten; derfor kode, cookie og `Origin`-kontroll.
26. **Hva ville du endret for flere brukere?** Innlogging, tilgangsstyring, samtidighetskontroll, sannsynligvis en serverdatabase og kryptert trafikk.
27. **Fakes kan lyve. Hvordan vet dere at databasekoden virker?** Egne tester mot ekte SQLite for lagring, relasjoner og migreringer.
28. **Hvordan vet du at AI-generert kode er riktig?** Ikke fullt ut. Jeg bruker krav, tester, CI, gjennomgang og praktisk prøving, og jeg må kunne forklare de sentrale delene. Tester viser ikke fravær av feil.
29. **Hva har du selv gjort?** Svar etter del 24, ærlig.
30. **Hva ville du gjort annerledes?** For eksempel: skrevet mer kode selv tidligere, avklart møtedato kontra møte fra start, og prøvd på en ren maskin tidligere. (Bruk bare det du faktisk mener.)

---

## 27. Demonstrasjonsplan (10–15 minutter)

Bruk **demoen**, aldri din egen database. Forbered: kjør `.\scripts\demo.ps1 reset` kvelden før, start med `scripts\Start-demo.cmd`, ha Visual Studio åpen på forhånd.

| Min | Del | Vis | Si |
|---|---|---|---|
| 0–1 | Introduksjon | forsiden | problemet og hvem det er for; at AI har skrevet det meste |
| 1–4 | Brukerflyt | boenheter → styresak → oppgave → dashbord | koblingene mellom modulene |
| 4–5 | Sikker sletting | slett boenhet med oppgaver | `RESTRICT` |
| 5–6 | Elbillading | avstemming | akkumulerte målerstander mot forbruk |
| 6–7 | Sikkerhetskopi | lag kopi, vis gjenopprettingssiden | hvorfor gjenoppretting skjer ved omstart (demoen tillater ikke gjenoppretting) |
| 7–11 | Kode | `BoardCaseForm.SaveAsync` → `BoardCaseService.RegisterAsync` → `BoardCase.UpdateDetails` → `EfBoardCaseRepository.AddAsync` | dataflyten i del 23 |
| 11–12 | Din egen kode | `MeetingStatusRules` og testene (hvis ferdig) | reglene og hvorfor |
| 12–13 | Tester og CI | `dotnet test` (ca. ett minutt, start tidlig), GitHub Actions | testtypene |
| 13–15 | Begrensninger og spørsmål | | sesjonsproblemet, kryptering, ren maskin |

**Reserveplan:** ta skjermbilder av hovedsidene og en grønn CI-kjøring på forhånd, i tilfelle noe ikke starter.
