# SameieHub: mine tekniske forklaringer

Her har jeg samlet teknologiene og valgene i SameieHub, slik at jeg kan forklare dem under presentasjonen. Alt viser til faktisk kode. Diagrammene står i [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md), og min rolle i prosjektet i [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md).

## Slik leser jeg begrunnelsene

| Merke | Betyr |
|---|---|
| **[Dokumentert]** | Begrunnelsen står allerede skrevet i prosjektet (kilden er oppgitt) |
| **[Utledet]** | Faglig begrunnelse som følger av koden og arkitekturen. Det er **ikke** en påstand om hva noen tenkte da valget ble gjort |
| **[Mulig alternativ]** | Noe man kunne valgt. Det sies **ikke** at det ble vurdert, med mindre det står |

> `DESIGN_DECISIONS.md` ble skrevet før backup, gjenoppretting og Windows-versjonen var ferdige. Der det står at dette ikke er laget, er det utdatert.

---

## 1. C# og .NET 10

- **Hva:** C# er et sterkt typet, objektorientert språk. .NET er kjøretiden og bibliotekene. Prosjektet retter seg mot `net10.0`.
- **Hvorfor:** **[Dokumentert]** `CLAUDE.md` og `DESIGN_DECISIONS.md` 1: stakken er valgt, og prosjektet er en Kodehode-innlevering der jeg lærer C#/.NET.
- **[Mulig alternativ]** Java, Python eller JavaScript/Node.
- **Fordeler:** feil fanges ved bygging; språk, web, database og test henger sammen. **Ulemper:** programmet trenger .NET-kjøretiden, derfor publiseres det *self-contained* (ca. 125 MB mappe, 40 MB installasjonsfil).
- **I koden:** alle `.csproj`; `<Nullable>enable</Nullable>`.
- **Fremfor alternativene:** jeg lærer C# på Kodehode, og alt fra database til nettleser kan skrives i samme språk.
- **Spørsmål:** *Hva er forskjellen på kompilering og kjøring i .NET?* C# kompileres til mellomkode (IL), som kjøretiden (CLR) oversetter til maskinkode når programmet kjører.

## 2. OOP: klasser, objekter, konstruktører, innkapsling og interfaces

- **Hva:** en **klasse** er en oppskrift, et **objekt** en forekomst. En **konstruktør** lager et gyldig objekt. **Innkapsling** skjuler tilstanden bak metoder med regler. Et **interface** er en kontrakt uten implementasjon.
- **Hvorfor:** **[Dokumentert]** (`DESIGN_DECISIONS.md` 6 og 9): reglene skal gjelde uansett hvem som oppretter dataene, og tjenester skal kunne testes uten database.
- **[Mulig alternativ]** «Anemiske» dataklasser med reglene i tjenester eller i UI.
- **Fordeler:** ett sted per regel. **Ulemper:** mer kode enn rene dataklasser.
- **I koden:** `BoardCase` (konstruktør, `UpdateDetails`, `ChangeStatus`); `IBoardCaseRepository` implementeres av `EfBoardCaseRepository` og `FakeBoardCaseRepository`.
- **Slik forklarer jeg det:** «Man kan ikke lage en styresak uten tittel, fordi konstruktøren kaller `UpdateDetails`, som validerer.»
- **Spørsmål:** *Hvorfor har `BoardCase` en privat, tom konstruktør?* EF Core trenger den for å bygge objektet fra databasen; ingen andre kan bruke den.

## 3. `public`, `private`, properties, `get` og `set`

- **Hva:** tilgangsmodifikatorer bestemmer hvem som ser et medlem. En **property** er et felt med kontrollert lesing (`get`) og skriving (`set`/`init`).
- **Hvorfor:** **[Utledet]** `public string Title { get; private set; }` lar alle lese, men bare entiteten endre.
- **I koden:** alle entiteter; `internal` brukes for hjelpeklasser som bare `Domain` skal se (`TextRules`), og for `Hosting/` i `Web` (testprosjektet får tilgang med `InternalsVisibleTo`).
- **[Mulig alternativ]** offentlige `set` (enklere, men da kan hvem som helst lage ugyldige objekter).
- **Slik forklarer jeg det:** «`private set` gjør at status bare kan endres gjennom `ChangeStatus`, som sjekker regelen.»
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
- **Slik forklarer jeg det:** «Mens databasen jobber, kan serveren gjøre andre ting.»
- **Spørsmål:** *Er `async` det samme som flere tråder?* Nei. Det handler om å ikke holde en tråd opptatt mens man venter.

## 6. Blazor Server og komponenter

- **Hva:** brukergrensesnitt skrevet i Razor (HTML + C#). Koden kjører på serveren, og endringer sendes til nettleseren over en vedvarende forbindelse (en «krets»).
- **Hvorfor:** **[Dokumentert]** (`ARCHITECTURE.md`, «Beslutninger»; alternativene WebAssembly og MAUI/WPF): «Én lokal prosess, ingen API, enklest å pakke».
- **Fremfor alternativene:** WebAssembly ville trengt et eget API mot databasen, og WPF/MAUI ville gitt et annet grensesnittspråk (XAML). Med Blazor Server holder det med ett program.
- **Fordeler:** komponentene kan bruke tjenestene direkte; testbar med bUnit. **Ulemper:** krever forbindelsen (brytes den, vises gjenkoblingsdialogen); programmet er en lokal webserver; en åpen forbindelse krever egen kontroll av sesjonsutløp (del 17).
- **I koden:** `Components/Pages/BoardCases/BoardCaseCreate.razor`, `BoardCaseForm.razor`; `[Parameter]`, `[SupplyParameterFromQuery]`, `OnInitializedAsync`, `EditForm`; `App.razor` bruker interaktiv rendering **uten prerender**.
- **Slik forklarer jeg det:** «Når du klikker, sendes klikket til serveren, C#-koden kjører, og bare det som endret seg på siden oppdateres.»
- **Spørsmål:** *Hva er forskjellen på Blazor Server og WebAssembly?* Server kjører koden på serveren; WebAssembly kjører den i nettleseren og ville trengt et API mot databasen.

## 7. SQLite, relasjonsdatabaser, SQL, fremmednøkler og integritet

- **Hva:** en relasjonsdatabase lagrer tabeller med rader; en **primærnøkkel** identifiserer en rad; en **fremmednøkkel** peker til en rad i en annen tabell. SQLite er en database i én fil.
- **Hvorfor:** **[Dokumentert]** (`ARCHITECTURE.md`): alternativer JSON-filer og SQL Server; «Én fil å sikkerhetskopiere, ingen server, relasjoner og migreringer».
- **Fremfor alternativene:** JSON-filer gir ingen relasjoner eller fremmednøkler, og SQL Server krever en server som brukeren må drifte.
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
- **Slik forklarer jeg det:** «Reglene bestemmer ikke hvor data lagres. Lagringen retter seg etter reglene.»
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

Totalt 1733 tester på `main` og 1847 på møtegrenen (xUnit 2.9.3, bUnit 2.15.2). Antallet viser ikke hvor godt de dekker virkeligheten.

- **AAA:** *Arrange* (klargjør), *Act* (én handling), *Assert* (kontroller).
- **Fake mot mock:** prosjektet bruker håndskrevne **fakes** (`FakeBoardCaseRepository` med `IsFailing`), ingen mock-bibliotek.
- **Spørsmål:** *Hvorfor ikke EF InMemory?* Den håndhever ikke fremmednøkler og oppfører seg ikke som SQLite.

## 14. TDD og testisolasjon

- **TDD:** test først, se den feile av riktig grunn, implementer, grønn, rydd. **[Dokumentert]** `CLAUDE.md`.
- **Isolasjon:** hver SQLite-test får en egen database i en unik midlertidig mappe (`SqliteTestDatabase`); tiden styres av `ManualTimeProvider`; testene rører aldri brukerens database.
- **Forbehold:** at testene finnes, beviser ikke at TDD ble fulgt i hver del.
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
- **Kjente begrensninger (si dem selv):** databasen er ikke kryptert; et annet program som samme bruker kan lese den; innhold som allerede vises, blir stående etter at sesjonen (8 timer) er utløpt, til neste handling; cookien er uten `Secure` (bare http lokalt); filen er usignert.
- **Spørsmål:** *Hvorfor holder det ikke med 127.0.0.1?* En annen nettside i nettleseren eller et annet program på maskinen kan også nå en lokal port.

**Utløpt sesjon:** en sesjon varer i 8 timer. Blazor holder forbindelsen åpen, så en kontroll bare ved oppkobling er ikke nok. `SessionCircuitHandler` (en `CircuitHandler`, rammeverkets utvidelsespunkt) kontrollerer derfor hver melding. Alternativet `RevalidatingServerAuthenticationStateProvider` ble valgt bort fordi det bare virker for komponenter som bruker autorisasjon.

## 18. Backup og gjenoppretting

- **Backup:** `SqliteDatabaseBackup.CreateBackupAsync` bruker SQLites egen online-backup (konsistent kopi mens programmet kjører), kontrollerer kopien og overskriver aldri en eksisterende fil.
- **Gjenoppretting:** `SqliteDatabaseRestore.PrepareAsync` kontrollerer og klargjør (oppgraderer en eldre kopi), men rører ikke databasen. `ApplyPendingRestore` kjører ved **neste oppstart**, flytter den gamle databasen til `restore\before-restore-…`, setter den nye på plass, og har en journal med sjekksummer så en avbrutt gjenoppretting kan fullføres eller angres.
- **Hvorfor [Utledet]:** å bytte en databasefil mens den er åpen er farlig; å gjøre det ved oppstart er trygt.
- **[Mulig alternativ]** kopiere filen direkte (kan gi en ufullstendig kopi med WAL), eller eksport til tekst.
- **Ulempe:** krever omstart; backupfilen er ukryptert.

## 19. Møteadministrasjonens datamodell og statusregler

**Status:** statusreglene er ferdige på grenen `feature/meeting-management` (commit `73240b1`). Resten av modulen er implementert av Claude på samme gren (ikke flettet til `main`). Krav og datamodell: [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md).

- **Statuser:** Planlagt → Gjennomført → Godkjent, og Avlyst. Godkjente og avlyste møter er låst. Et godkjent møte kan gjenåpnes til Gjennomført.
- **I koden:** `MeetingStatusRules` har `CanChange`, `EnsureCanChange`, `CanEdit` og `EnsureCanEdit`. `CanChange` bruker `switch` på paret `(from, to)`, og alt som ikke står i listen, gir `false`.
- **Hvorfor en egen statisk klasse:** reglene har ingen tilstand og trenger ingen database, så de kan testes helt alene.
- **Hvorfor både `Can…` og `Ensure…`:** brukergrensesnittet spør hva som er lov (`Can`), mens handlinger som ikke skal skje, stoppes med et unntak (`Ensure`).
- **Testene:** 44 testtilfeller med `[Theory]` og `[InlineData]`: alle 16 kombinasjonene, redigeringsreglene, ugyldige verdier og gjenåpning.
- **Min del:** jeg skrev koden inn i Visual Studio med kodeeksempler og veiledning fra ChatGPT.
- **Resten av modulen:** hver godkjenning lagrer en referatversjon, og migreringen legger bare til nye tabeller, så eksisterende data beholdes. `Meeting` bruker reglene mine i `MarkChanged` og `ChangeStatus`.
- **Spørsmål:** *Hva skjer med `(MeetingStatus)99`?* `Enum.IsDefined` er `false`, og metoden kaster `ArgumentOutOfRangeException`.

## 20. Kjente begrensninger og teknisk gjeld

| Område | Begrensning |
|---|---|
| Tilgang | ingen innlogging; innhold som allerede vises, blir stående etter at sesjonen er utløpt, til neste handling |
| Data | ukryptert database og backup; ingen endringshistorikk |
| Bruk | én bruker; ingen samtidighetskontroll ved to faner |
| Kode | noe gjentakelse (`…FormModel`, `ToDetails`, egne valideringshjelpere i `BoardCase` ved siden av `TextRules`) |
| Distribusjon | usignert; ren maskin, annen Windows-bruker og Firefox ikke testet |
| Dokumentasjon | enkelte eldre dokumenter er utdaterte (se statusmerknaden øverst) |

Teknisk gjeld er snarveier man bør betale tilbake senere. **Videreutvikling:** møter på oversikten, utskrift av referat, test på ren maskin, signert installasjon og brukertest med et styre.

## 21. Arbeidsdeling og bruk av AI

Jeg har vært prosjektets kravstiller, beslutningstaker og arkitekturansvarlige. Jeg har bestemt krav, funksjoner, prioriteringer og design, prøvd programmet og fulgt opp GitHub og kvaliteten. Arkitekturvalgene har jeg tatt med teknisk veiledning og støtte fra AI. Claude Code har implementert det meste. Mitt eget kodearbeid er `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs`, med veiledning og kodeeksempler fra ChatGPT. Commits med AI-bidrag fra Claude har linjen `Co-Authored-By`. Min egen beskrivelse står i [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md).

## 22. Når jeg ikke vet svaret

Jeg sier «det må jeg se i koden», åpner filen og leser. Eller: «Det vet jeg ikke sikkert, men jeg tror … fordi …».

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

## 24. Koden jeg har arbeidet med

> «Jeg har arbeidet med `MeetingStatusRules` og testene i `MeetingStatusRulesTests`: reglene for hvilke statusoverganger et møte kan ha, og vernet mot å endre godkjente og avlyste møter. Jeg skrev koden inn i Visual Studio med kodeeksempler og veiledning fra ChatGPT, gikk gjennom forklaringene og kjørte testene. Det meste av resten av programmet er skrevet av Claude Code etter mine krav og godkjenninger.»

Commit `73240b1` på `feature/meeting-management`. 44 beståtte testtilfeller, 1777 av 1777 totalt.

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
| Jeg skriver statusreglene selv | tidsbegrenset unntak i `CLAUDE.md` | en reell, avgrenset del | hele modulen selv eller bare AI |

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
24. **Hva er svakheten ved tilgangsvernet?** Det er ingen innlogging, så vernet skiller ikke mellom personer. Sesjonen kontrolleres for hver melding, men det som allerede vises på skjermen, blir stående etter utløp til neste handling.
25. **Hvorfor ikke bare stole på 127.0.0.1?** Andre nettsider og programmer på maskinen kan nå porten; derfor kode, cookie og `Origin`-kontroll.
26. **Hva ville du endret for flere brukere?** Innlogging, tilgangsstyring, samtidighetskontroll, sannsynligvis en serverdatabase og kryptert trafikk.
27. **Fakes kan lyve. Hvordan vet dere at databasekoden virker?** Egne tester mot ekte SQLite for lagring, relasjoner og migreringer.
28. **Hvordan vet du at AI-generert kode er riktig?** Jeg kan ikke vite det fullt ut. Jeg bruker tydelige krav, automatiske tester, CI, gjennomgang og praktisk prøving, og jeg jobber med å forstå de sentrale delene. Tester viser ikke at det ikke finnes feil.
29. **Hva har du selv gjort?** Krav, funksjoner, prioriteringer, design, godkjenninger, utprøving og oppfølging av GitHub og kvalitet. Av kode: `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs`, med veiledning og kodeeksempler fra ChatGPT.
30. **Forklar en av dine egne tester.** `CanChange_AllStatusCombinations_ReturnsExpectedResult` er en `[Theory]` med 16 `[InlineData]`-rader, én per kombinasjon. Hver rad sier fra-status, til-status og forventet svar, så samme testmetode kjøres 16 ganger.

---

## 27. Demonstrasjonsplan (10–15 minutter)

Bruk **demoen**, aldri din egen database. Forbered: kjør `.\scripts\demo.ps1 reset` kvelden før, start med `scripts\Start-demo.cmd`, ha Visual Studio åpen på forhånd.

| Min | Del | Vis | Si |
|---|---|---|---|
| 0–1 | Introduksjon | forsiden | problemet, hvem det er for, og hvordan jeg har arbeidet |
| 1–4 | Brukerflyt | boenheter → styresak → oppgave → dashbord | koblingene mellom modulene |
| 4–5 | Sikker sletting | slett boenhet med oppgaver | `RESTRICT` |
| 5–6 | Elbillading | avstemming | akkumulerte målerstander mot forbruk |
| 6–7 | Sikkerhetskopi | lag kopi, vis gjenopprettingssiden | hvorfor gjenoppretting skjer ved omstart (demoen tillater ikke gjenoppretting) |
| 7–10 | Kode | `BoardCaseForm.SaveAsync` → `BoardCaseService.RegisterAsync` → `BoardCase.UpdateDetails` → `EfBoardCaseRepository.AddAsync` | dataflyten i del 23 |
| 10–12 | Min egen kode | `MeetingStatusRules` og testene (på møtegrenen) | reglene, `switch`, `Can`/`Ensure`, `[Theory]` |
| 12–13 | Tester og CI | `dotnet test` (ca. ett minutt, start tidlig), GitHub Actions | testtypene |
| 13–15 | Begrensninger og spørsmål | | kryptering, usignert installasjon, ren maskin |

**Før jeg starter:** velg riktig gren for det jeg skal vise (`git switch feature/meeting-management` for møtereglene).

**Reserveplan:** ta skjermbilder av hovedsidene og en grønn CI-kjøring på forhånd, i tilfelle noe ikke starter.
