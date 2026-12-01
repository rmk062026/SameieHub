# Min presentasjonsguide

Slik vil jeg presentere SameieHub for lærerne på Kodehode, med øvingsspørsmål og svar. Svarene bygger på koden og dokumentasjonen. Jeg øver på å si dem med egne ord.

Mer stoff: [KODEHODE_TECHNICAL_EXPLANATIONS.md](KODEHODE_TECHNICAL_EXPLANATIONS.md) (teknologier, 30 spørsmål og tidsplan for en lengre demonstrasjon), [SYSTEM_DIAGRAMS.md](SYSTEM_DIAGRAMS.md), [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md) og [DEMO.md](DEMO.md).

## 1. Kort introduksjon (30 sekunder)

> SameieHub er et lokalt administrasjonsprogram for et lite sameie med tomannsboliger. Det samler boenheter og eiere, styresaker med vedtak, oppgaver og vedlikehold med frister, og elbillading, og viser det viktigste på en oversiktsside. Det er bygget med C#, .NET 10, Blazor og SQLite. Jeg har styrt utviklingen med AI som hjelpemiddel.

## 2. Problemet programmet løser

Et lite sameie trenger oversikt over **hvem som eier hva**, **hvilke saker styret behandler og hva som er vedtatt**, **hva som skal gjøres og når**, og i vårt tilfelle **strømforbruket på elbilladerne**. Programmet er lokalt, uten sky, fordi dataene inneholder personopplysninger.

## 3. Arkitekturen (to minutter)

```mermaid
graph TD
    Web["Web<br/>Blazor-sider"] --> Domain["Domain<br/>regler og tjenester"]
    Web --> Infra["Infrastructure<br/>EF Core + SQLite"]
    Infra --> Domain
```

1. **Domain** inneholder reglene (`HousingUnit`, `TaskItem`, `Meeting` og `MeetingStatusRules` på møtegrenen) og tjenestene. Det vet ingenting om database eller nettleser.
2. **Infrastructure** lagrer i SQLite med EF Core og implementerer interfacene Domain definerer (`IHousingUnitRepository` → `EfHousingUnitRepository`).
3. **Web** viser sidene og kaller tjenestene gjennom Dependency Injection.
4. En arkitekturtest (`DependencyDirectionTests`) passer på at Domain aldri begynner å bruke EF Core eller Blazor.

## 4. Demonstrasjon (5–8 minutter)

Jeg bruker demoen, så min egen database ikke røres: dobbeltklikk `scripts\Start-demo.cmd` og åpne <http://localhost:5100>.

1. **Oversikt:** det som haster, og kommende saker med møtedato.
2. **Boenheter:** åtte boenheter, en med to eiere, og laderen fra boenhetssiden.
3. **Elbillading:** ladere, hovedmåler og avstemming.
4. **Styresaker:** en vedtatt sak med vedtaksdato og tilhørende oppgaver.
5. **Oppgaver:** søk og filter, fullfør en forfalt oppgave og se at oversikten endres.
6. **Sikker sletting:** prøv å slette en boenhet som har oppgaver, og forklar `RESTRICT`.
7. **Møter:** opprett et møte, legg til et agendapunkt og et vedtak, marker det gjennomført, godkjenn og vis at det er låst. Demoen har ingen møter fra før.
8. **Sikkerhetskopi:** lag en kopi (gjenoppretting er slått av i demoen).
9. **Min kode:** `MeetingStatusRules.cs` og testene (på grenen `feature/meeting-management`).

Møtedelen finnes bare på grenen `feature/meeting-management`, så demoen må startes derfra.

Går noe galt: stopp programmet og kjør `.\scripts\demo.ps1 reset`.

## 5. Hvorfor disse teknologiene

| Valg | Fremfor | Fordi |
|---|---|---|
| C#/.NET 10 | for eksempel Java, Python, JavaScript | det jeg lærer; samme språk hele veien |
| Blazor Server | WebAssembly, WPF/MAUI | én lokal prosess, ingen API |
| SQLite + EF Core | JSON-filer, SQL Server | én fil, ingen server, fremmednøkler og migreringer |
| xUnit og bUnit | bare manuell testing | raske tester av regler og komponenter |

## 6. Hvordan jeg har arbeidet

- Jeg har vært prosjektets kravstiller, beslutningstaker og arkitekturansvarlige, med teknisk veiledning og støtte fra AI i arkitekturvalgene.
- Jeg har bestemt krav, prioriteringer og design, delt arbeidet i milepæler og godkjent hver av dem.
- Claude Code har implementert det meste etter faste regler i `CLAUDE.md`. ChatGPT har vært sparringspartner og veileder.
- Jeg har krevd bevis (bygg, tester, CI) og at det skilles mellom testet og ikke testet.
- Mitt eget kodearbeid er `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs`, med kodeeksempler og veiledning fra ChatGPT (commit `73240b1`).

## 7. Kjente begrensninger

Én bruker og ingen innlogging; ukryptert database; usignert installasjon; ikke prøvd på ren maskin eller av andre brukere; møteadministrasjonen er ny, ligger på egen gren og er lite prøvd for hånd; ingen endringshistorikk.

## 8. Videreutvikling

Møter på oversikten, utskrift av referat, test på ren maskin, signert installasjon, brukertest med et styre.

## 9. Øvingsspørsmål

**1. Forskjellen på `class` og `record`?** En `class` er et objekt med identitet og atferd (`HousingUnit` har `Id` og regler). En `record` sammenlignes på verdiene sine og egner seg til pakker med data, som `TaskItemDetails`; `with` lager en endret kopi.

**2. Hvorfor `private set`?** Så ingen utenfra kan sette objektet i en ugyldig tilstand. Endringer går gjennom metoder som validerer.

**3. Hva er et interface, og hvorfor trenger `HousingUnitService` et?** En kontrakt uten implementasjon. Tjenesten bruker `IHousingUnitRepository`; appen gir den en EF-implementasjon, testene en fake.

**4. Forklar Dependency Injection.** `TaskItemService` ber om repositories i konstruktøren. Registreringen i `ServiceCollectionExtensions` og `WebAppSetup` bestemmer hvilke klasser som leveres.

**5. Hvorfor `IDbContextFactory`?** En Blazor-forbindelse lever lenge, og en delt `DbContext` ville gitt utdaterte data. Hver operasjon får sin egen.

**6. Hva er en migrering, og hva om man endrer en gammel?** En versjonert skjemaendring. En database som har kjørt den, kjører den ikke på nytt, så man lager alltid en ny.

**7. Hvorfor SQLite?** Lokalt program for én bruker: én fil, ingen server, men likevel fremmednøkler og migreringer.

**8. `Restrict` mot `Cascade`?** `Cascade` sletter det som peker på raden. `Restrict` nekter. Jeg vil ikke miste data stille.

**9. Hvordan vet programmet at en SQLite-feil er et fremmednøkkelbrudd?** Det leser SQLites utvidede feilkode (787 og 1811) i `SqliteConstraintErrors`, og for 1811 også at meldingen nevner FOREIGN KEY.

**10. Hvor skjer valideringen?** I domenet. Skjemaet sjekker bare påkrevde felt. Domenet kaster `ArgumentException` med feltnavnet, og skjemaet viser en norsk melding.

**11. «Alt eller ingenting» i `UpdateDetails`?** Alle verdier valideres før noe tilordnes.

**12. Hvorfor UTC, og hvordan beregnes «forfalt»?** UTC er entydig. «Forfalt» beregnes av `TaskItem.IsOverdue(today)` med norsk dato, og lagres aldri.

**13. Hvorfor ikke EF InMemory i testene?** Den håndhever ikke fremmednøkler. Lagringstestene bruker ekte SQLite.

**14. Fake eller mock?** En fake er en enkel, virkende erstatning. Prosjektet bruker fakes, ikke mock-bibliotek.

**15. Fakes etterligner ikke SQL. Hvordan vet du at databasekoden virker?** Egne tester mot ekte SQLite for lagring, relasjoner og migreringer.

**16. Hvordan vet du at AI-generert kode er riktig?** Ikke fullt ut. Jeg bruker krav, tester, CI, arkitekturtest, gjennomgang og praktisk prøving, og jobber med å forstå koden.

**17. Hva har du gjort, og hva har AI gjort?** Se del 6, og [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md).

**18. Forklar `MeetingStatusRules`.** `CanChange` svarer om en overgang er lov, med `switch` på `(from, to)`. `EnsureCanChange` kaster hvis den ikke er det. `CanEdit` og `EnsureCanEdit` låser godkjente og avlyste møter. Ugyldige `enum`-verdier avvises.

**19. Hva er en `[Theory]`?** En test som kjøres én gang per `[InlineData]`-rad, med ulike verdier.

**20. Hva ville du endret for flere brukere?** Innlogging og tilgangsstyring, samtidighetskontroll, en serverdatabase og kryptert trafikk.

**21. Hva ville du gjort annerledes?** For eksempel avklart forholdet mellom møtedato og møter tidligere, testet på en ren maskin tidligere, og skrevet mer av koden selv.

## 10. Sjekkliste før presentasjonen

- [ ] `dotnet test SameieHub.slnx` er grønn, og CI er grønn.
- [ ] Demoen er nullstilt (`.\scripts\demo.ps1 reset`).
- [ ] Jeg står på riktig gren når jeg viser møtekoden.
- [ ] Jeg kan forklare veien fra klikk til database (diagram 2).
- [ ] Jeg kan forklare statusreglene og testene uten å lese.
- [ ] Jeg har lest [MY_CONTRIBUTIONS.md](MY_CONTRIBUTIONS.md) og oppdatert det som har endret seg.
