# SameieHub

![CI](https://github.com/rmk062026/SameieHub/actions/workflows/ci.yml/badge.svg)

SameieHub er et lokalt administrasjonsprogram for små sameier med selveide boliger. Det samler oversikten over boenheter og eiere, styresaker, møter, oppgaver og elbillading på én maskin, uten skytjeneste og uten abonnement. Programmet åpnes i nettleseren, men både serveren og databasen ligger lokalt.

Prosjektet er min innlevering i C#/.NET hos Kodehode, og jeg ønsker å bygge videre på det etterpå. Det er laget for én lokal bruker og har ikke innlogging.

> **Gren:** Møteadministrasjonen ligger foreløpig på grenen `feature/meeting-management` og er ikke flettet til `main`. Bytt til den grenen for å få alt som er beskrevet her (se [Klone og bygge](#klone-og-bygge)).

## Velg hvordan du vil starte

| Du vil … | Bruk | Trenger .NET SDK | Database |
|---|---|---|---|
| se programmet med eksempeldata | [Demoversjonen](#demoversjonen) | Ja | Egen demodatabase |
| prøve med tomme eller egne testdata | [Egen testdatabase](#egen-testdatabase-anbefalt-for-sensor) | Ja | Filen du velger |
| bruke programmet uten utviklingsverktøy | [Windows-versjonen](#windows-versjonen) | Nei | Den ordinære |
| utvikle videre | [`dotnet run`](#vanlig-utviklingsstart) | Ja | Den ordinære |

**Sensor:** klon, bytt gren, og start demoen eller en egen testdatabase. Da berøres ikke den ordinære databasen.

## Systemkrav

- **Windows, 64-bit.** Programmet er utviklet og testet på Windows 11, og CI kjører på Windows. Andre operativsystemer er ikke prøvd.
- **En moderne nettleser.** Programmet er hovedsakelig prøvd i en Chromium-basert nettleser.
- **For å bygge og teste:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) og Git. Internett trengs første gang for å hente NuGet-pakker.
- **For den ferdige Windows-versjonen:** verken .NET, Visual Studio eller internett. Alt som trengs, følger med.
- **Bare for å bygge installasjonsfilen:** [Inno Setup 6](https://jrsoftware.org/isinfo.php).

## Klone og bygge

Kommandoene er for PowerShell.

```powershell
git clone https://github.com/rmk062026/SameieHub.git
```

```powershell
cd SameieHub
```

```powershell
git switch feature/meeting-management
```

```powershell
dotnet build SameieHub.slnx
```

## Demoversjonen

Demoen bruker et oppdiktet sameie (Fiktivdalen Sameie) med boenheter, styresaker, oppgaver og elbillading. Møter er ikke med i demodataene, men du kan registrere dem selv.

Dobbeltklikk `scripts\Start-demo.cmd` i Filutforsker, eller kjør:

```powershell
.\scripts\demo.ps1 launch
```

Demodatabasen opprettes hvis den mangler, programmet starter på <http://localhost:5100>, og nettleseren åpnes. Avslutt med Ctrl+C eller ved å lukke vinduet.

Nekter PowerShell å kjøre skriptet:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\demo.ps1 launch
```

Demodatabasen ligger i `%LOCALAPPDATA%\SameieHubDemo\sameiehub-demo.db`. Den ordinære databasen berøres ikke.

### Nullstille demoen

> **Advarsel:** Nullstilling **sletter demodatabasen med alt du har registrert eller endret i demoen**, og lager nye demodata. Det kan ikke angres. Vil du beholde noe, lag en sikkerhetskopi i demoen først.

Stopp demoen. Dobbeltklikk `scripts\Nullstill-demo.cmd` (spør om bekreftelse), eller kjør denne, som **sletter uten å spørre**:

```powershell
.\scripts\demo.ps1 reset
```

Datoene i demoen regnes ut fra dagen den lages, så en nullstilling gir ferske frister og møtedatoer. Mer i [docs/DEMO.md](docs/DEMO.md).

## Egen testdatabase (anbefalt for sensor)

Miljøvariabelen `Database__Path` (to understreker) styrer hvilken databasefil programmet bruker. Sett den **i samme PowerShell-vindu** før du starter:

```powershell
$env:Database__Path = "$env:TEMP\sameiehub-sensor.db"
```

```powershell
dotnet run --project src/SameieHub.Web
```

Åpne <http://localhost:5254> hvis nettleseren ikke åpnes selv. Avslutt med Ctrl+C.

- Filen opprettes automatisk og er tom første gang.
- Kontroller i vinduet at det står `Using database` etterfulgt av mappen og filnavnet du valgte.
- Variabelen gjelder bare dette PowerShell-vinduet. Fjern den slik, eller lukk vinduet:

```powershell
Remove-Item Env:Database__Path
```

## Vanlig utviklingsstart

```powershell
dotnet run --project src/SameieHub.Web
```

> **Obs:** Uten `Database__Path` brukes den **ordinære databasen**, `%LOCALAPPDATA%\SameieHub\sameiehub.db`. Er den laget av en eldre versjon, oppgraderes den ved oppstart, og denne startmåten tar ingen automatisk kopi først. En oppgradert database kan ikke åpnes av den eldre versjonen. `dotnet run` har heller **ingen tilgangsbeskyttelse** og er ment for utvikling.

## Windows-versjonen

Windows-versjonen er en selvstendig utgave som kjører uten .NET og Visual Studio. Den er en **intern testversjon**: det er ikke laget noen utgivelse, installasjonsfilen er **ikke signert**, og den bør bare brukes med fiktive data.

### Skaffe filene

Det finnes ingen nedlastingsside. Du har to muligheter:

1. **Fra GitHub Actions:** åpne en grønn kjøring av [CI-arbeidsflyten](https://github.com/rmk062026/SameieHub/actions/workflows/ci.yml) for grenen, og last ned artefakten `SameieHub-windows-installer`. Du må være innlogget på GitHub, og artefakten slettes etter 7 dager.
2. **Bygge selv** (krever .NET 10 SDK). Installasjonsfilen krever også Inno Setup og havner i `artifacts\installer\`:

```powershell
.\scripts\Build-Installer.ps1 -Version 1.0.0-test.1
```

En zip-fil uten installasjon (havner i `artifacts\windows\`) lages slik:

```powershell
.\scripts\Publish-Windows.ps1 -Version 1.0.0-test.1
```

### Starte uten utviklingsverktøy

- **Installasjonsfil:** kontroller SHA-256 mot `.sha256`-filen, kjør `SameieHub-<versjon>-win-x64-Setup.exe`, og start **SameieHub** fra Start-menyen. Installasjonen krever ikke administratorrettigheter.
- **Zip-fil:** pakk ut hele filen til en vanlig mappe og dobbeltklikk `SameieHub.exe`.

Windows kan vise «Windows beskyttet PC», fordi filen ikke er signert. Les [brukerveiledningen](docs/BRUKERVEILEDNING.md) om hvordan du kontrollerer filen før du velger å kjøre den.

Nettleseren åpnes automatisk, og bare den får tilgang (i 8 timer). Programmet lytter kun på `127.0.0.1`. Avslutt med **Avslutt SameieHub** nederst i menyen. Å lukke nettleseren avslutter ikke programmet.

Windows-versjonen bruker den ordinære databasen. Vil du teste en utpakket zip-versjon mot en egen fil, start den fra PowerShell i programmappen (demodatabasen kan ikke brukes her):

```powershell
$env:Database__Path = "$env:TEMP\sameiehub-windows-test.db"; .\SameieHub.exe
```

## Funksjoner

| Område | Innhold |
|---|---|
| **Oversikt** | Forfalte oppgaver, åpne oppgaver og åpne styresaker, det som må følges opp, kommende saker med møtedato og status for elbillading |
| **Boenheter og eiere** | Register med adresse, bolignummer, seksjonsnummer, boligtype, areal og merknader, inntil to eiere med kontaktopplysninger, søk, deaktivering og sletting |
| **Styresaker** | Status, prioritet, møtedato, vedtak med vedtaksdato, søk og filtre, kobling til boenhet og oppgaver |
| **Møter** | Styremøter og årsmøter med agenda, deltakere, referat, forslag og vedtak, godkjenning og låsing, bevarte referatversjoner og oppfølgingsoppgaver |
| **Oppgaver** | Generelle oppgaver og vedlikehold med frist, ansvarlig, prioritet og status, søk og filtre |
| **Elbillading** | Ladeanlegg med hovedmåler, ladere med undermålere i to sikringsskap, manuelle avlesninger, historikk med korrigering og avstemming |
| **Sikkerhetskopi** | Lage, kontrollere og gjenopprette en kopi av hele databasen |

## Kort brukerveiledning

Alle områdene velges i menyen.

### Boenheter og eiere

1. Gå til **Boenheter** og velg **Ny boenhet**. Bare adressen er obligatorisk.
2. Fyll inn eier 1 hvis du har opplysningene. **+ Legg til eier 2** gir plass til en eier til.
3. På boenhetens side kan du **redigere**, **deaktivere** og **reaktivere**. Deaktivering beholder historikken.
4. **Slett boenheten** fjerner den permanent. En boenhet som styresaker, oppgaver eller en lader viser til, kan ikke slettes.

### Styresaker

1. Gå til **Styresaker** og velg **Ny styresak**. Velg om saken gjelder hele sameiet eller en boenhet.
2. Fra saken kan du starte behandlingen, registrere vedtak, avslutte og gjenåpne.
3. Møtedatoen er bare en registrert dato. SameieHub sender ingen innkallinger.

### Møter

1. Gå til **Møter** og velg **Nytt møte**: tittel, type (styremøte eller årsmøte/sameiermøte) og dato.
2. Legg til agendapunkter og deltakere. Under hvert punkt kan du skrive referat og registrere forslag og vedtak. Et punkt kan kobles til en styresak.
3. Velg **Marker som gjennomført**, fyll ut referatet og velg **Godkjenn referatet**.
4. Et godkjent møte er låst. **Gjenåpne møtet** hvis noe må rettes. Den godkjente versjonen beholdes, og neste godkjenning lager en ny.
5. Fra et vedtatt forslag kan du velge **Lag oppfølgingsoppgave**.

Planlagte møter kan avlyses. Bare planlagte og avlyste møter som aldri har vært godkjent, kan slettes. En styresak som er brukt i et møte, kan ikke slettes.

### Oppgaver

1. Gå til **Oppgaver** og velg **Ny oppgave**. Under flere valg kan du velge kategori (generell eller vedlikehold), prioritet og kobling til en styresak.
2. Hurtigvalgene viser åpne, forfalte og fullførte oppgaver.
3. **Marker som fullført** og **Gjenåpne oppgaven** endrer status.

### Elbillading

1. Gå til **Elbillading** og opprett ladeanlegget. Hovedmåleren opprettes automatisk.
2. Registrer ladere med **Ny lader**: én per boenhet, med undermåler i sikringsskap 1 eller 2.
3. Under **Ny avlesning** skriver du inn målerstandene slik målerne viser dem. Den første avlesningen blir startverdien.
4. **Avstemming** sammenligner forbruket på hovedmåleren med summen av undermålerne. Feilregistrerte avlesninger rettes fra målerens historikk.

SameieHub beregner ikke strømregning og henter ikke data fra laderne.

### Sikkerhetskopiering og gjenoppretting

1. Gå til **Sikkerhetskopi** og velg **Lag og last ned sikkerhetskopi**. Flytt filen fra nedlastingsmappen til et trygt sted.
2. For å gjenopprette: åpne **Gjenopprett fra sikkerhetskopi**, velg filen, les sammenligningen mellom dagens data og kopien, og bekreft.
3. **Gjenopprettingen skjer først ved omstart.** I Windows-versjonen velger du **Avslutt og start på nytt**. Ved `dotnet run` og i demoen stopper du programmet (Ctrl+C) og starter det igjen på samme måte, med samme `Database__Path`.
4. Resultatet vises på forsiden. Frem til omstarten kan du avbryte.

Gjenoppretting **erstatter alle dataene**. Dataene du hadde, tas vare på i mappen `restore` ved siden av databasen.

## Data og lagring

Alt lagres lokalt i én SQLite-fil. Ingenting sendes til internett.

| Hva | Hvor |
|---|---|
| Ordinær database | `%LOCALAPPDATA%\SameieHub\sameiehub.db` (med eventuelle `-wal`- og `-shm`-filer) |
| Demodatabase | `%LOCALAPPDATA%\SameieHubDemo\sameiehub-demo.db` |
| Egen database | Stien i `Database__Path` |
| Data fra før en gjenoppretting | `restore\` ved siden av databasen |
| Kopi fra før en databaseoppgradering (bare Windows-versjonen) | `pre-migration\` ved siden av databasen |
| Loggfiler (bare Windows-versjonen) | `logs\` ved siden av databasen |

**Sikkerhetskopien** er én `.db`-fil med hele databasen: boenheter og eiere, styresaker, møter med referatversjoner, oppgaver og elbillading. Programfiler og loggfiler er ikke med.

Viktige begrensninger:

- Databasen og sikkerhetskopiene er **ikke kryptert** og kan inneholde navn, telefonnumre og e-postadresser. Ikke del dem i e-post eller åpne mapper.
- Det tas **ingen automatisk sikkerhetskopi** etter tidsplan.
- En sikkerhetskopi fra en eldre versjon oppgraderes ved gjenoppretting. En kopi fra en nyere versjon avvises.
- Avinstallasjon av Windows-versjonen sletter ikke dataene.

## Teknologi og prosjektstruktur

| Teknologi | Brukes til |
|---|---|
| C# og .NET 10 | Hele programmet |
| Blazor Web App (Interactive Server) | Brukergrensesnittet |
| Entity Framework Core og SQLite | Lagring og migreringer |
| xUnit og bUnit | Automatiske tester |
| GitHub Actions | Bygg og test |
| Inno Setup | Installasjonsfil for Windows |

```text
SameieHub.slnx
├── src
│   ├── SameieHub.Domain          entiteter, forretningsregler, tjenester og repository-grensesnitt
│   ├── SameieHub.Infrastructure  EF Core, SQLite, migreringer, sikkerhetskopi og demodata
│   └── SameieHub.Web             Blazor-sider, oppstart og Windows-modus
├── tests
│   └── SameieHub.Tests           tester for alle lag
├── scripts                       demo, publisering, installasjonsfil og pakketester
├── installer, packaging          oppsett for Windows-versjonen
└── docs                          dokumentasjon
```

`Domain` kjenner verken til database eller brukergrensesnitt. `Infrastructure` og `Web` avhenger av `Domain`, og `Web` setter delene sammen ved oppstart. Egne tester kontrollerer at `Domain` holder seg uavhengig.

## Tester og CI

Kjør alle testene fra prosjektmappen:

```powershell
dotnet test SameieHub.slnx
```

Bare testene for møtestatusreglene:

```powershell
dotnet test SameieHub.slnx --filter "FullyQualifiedName~MeetingStatusRules"
```

Testene bruker midlertidige databaser og fiktive data. Per 2. desember 2026 er det 1847 automatiske tester.

[GitHub Actions](https://github.com/rmk062026/SameieHub/actions/workflows/ci.yml) kjører på pull requests og ved push til `main`:

| Jobb | Kontrollerer |
|---|---|
| `build-and-test` | Bygger og kjører alle testene i Release |
| `windows-package` | Publiserer Windows-programmet og røyktester det |
| `windows-installer` | Bygger installasjonsfilen og tester installasjon, oppdatering, avbrutt oppdatering og avinstallasjon |

### Manuell testing

- **Jeg (prosjekteieren)** har selv testet sikkerhetskopiering og gjenoppretting manuelt, og det fungerte. Jeg har også startet demoen, opprettet møte og agendapunkter, redigert et agendapunkt og flyttet punkter.
- **Claude Code** har kontrollert møteflyten, sikkerhetskopiering og gjenoppretting og Windows-pakken på utviklingsmaskinen med fiktive data.

## Status og begrensninger

### Ferdig

Alle funksjonene i tabellen over er implementert. Møteadministrasjonen venter på fletting til `main`.

### Kjente begrensninger

- Én lokal bruker, ingen innlogging, ingen tilgang fra andre maskiner og bare ett sameie.
- Databasen og sikkerhetskopiene er ikke kryptert.
- Installasjonsfilen er ikke signert, og det er ikke laget noen utgivelse eller automatisk oppdatering.
- `dotnet run` og demoen har ingen tilgangsbeskyttelse.
- Når tilgangen utløper i Windows-versjonen, går ulagret tekst tapt. Start SameieHub på nytt fra Start-menyen for å få ny tilgang.
- Møter vises ikke på oversikten, og referater kan ikke skrives ut eller eksporteres til PDF.
- Elbillading har bare manuelle avlesninger.
- Ikke testet: ren Windows-maskin, annen Windows-bruker, skjermleser, fullstendig tastaturbruk og to faner samtidig. Møtedelen er ikke prøvd i Edge eller Firefox.

### Videre planer (ikke implementert)

Blant annet automatisk valg av møtedeltakere, referat som PDF, strømavregning, synkronisering med en ladeapp, brukersystem og støtte for flere sameier. Se [docs/ROADMAP.md](docs/ROADMAP.md).

## Min rolle og bruken av AI

Jeg har vært prosjektets kravstiller, beslutningstaker og arkitekturansvarlige. Jeg har bestemt krav, funksjoner, prioriteringer og design, prøvd programmet og fulgt opp GitHub og kvaliteten. Arkitekturvalgene har jeg tatt med teknisk veiledning og støtte fra AI.

Prosjektet er utviklet med omfattende AI-hjelp. Claude Code har skrevet det meste av koden, testene og dokumentasjonen, inkludert denne siden, og ChatGPT har gitt teknisk veiledning. Mitt eget kodearbeid er `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs`, som jeg skrev med veiledning og kodeeksempler fra ChatGPT.

Mer i [min beskrivelse av rollen](docs/PROJECT_OWNERSHIP_AND_AI.md) og [mine bidrag](docs/MY_CONTRIBUTIONS.md).

## Dokumentasjon

| Dokument | Innhold |
|---|---|
| [docs/README.md](docs/README.md) | Indeks og anbefalt leserekkefølge |
| [Brukerveiledning](docs/BRUKERVEILEDNING.md) | Installere, bruke, oppdatere og avinstallere |
| [Demo](docs/DEMO.md) | Demodata og kommandoer |
| [Systemdiagrammer](docs/SYSTEM_DIAGRAMS.md) | Arkitektur, dataflyt og database |
| [Teknologivalg](docs/KODEHODE_TECHNICAL_EXPLANATIONS.md) | Valg og alternativer, forklart |
| [Prosjektstruktur](docs/PROJECT_STRUCTURE.md) og [arkitektur](docs/ARCHITECTURE.md) | Hva ligger hvor, og beslutninger underveis |
| [Møtekrav](docs/MEETING_REQUIREMENTS.md) | Krav og datamodell for møtene |
| [Testing](docs/TESTING.md) og [utvikling](docs/DEVELOPMENT.md) | Teststrategi og utviklerkommandoer |
| [Utgivelsesprosess](docs/RELEASE_PROCESS.md) og [sjekkliste](docs/RELEASE_CHECKLIST.md) | Bygging og status for Windows-versjonen |
