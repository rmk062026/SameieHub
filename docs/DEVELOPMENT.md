# Utvikling

## Krav
Windows, .NET 10 SDK, Git og en editor (prosjektet har brukt Visual Studio 2026). GitHub CLI (`gh`) brukes til pull requests.

## Kommandoer
```powershell
dotnet restore SameieHub.slnx
dotnet build SameieHub.slnx
dotnet test SameieHub.slnx
dotnet run --project src/SameieHub.Web
```

## Git-arbeidsflyt
- Repo `rmk062026/SameieHub`. Hovedgrenen er `main`; endringer lages på egen gren og flettes med pull request etter eierens godkjenning.
- Lokal Git-identitet `rmk062026`.
- Før push: `git status`, `git remote -v`, `git config user.name` / `user.email`, `gh api user --jq .login`.
- Conventional Commits; ingen force-push; ingen databasefiler eller backuper i repo.

## Database
Programmet velger database før noe opprettes eller åpnes (`Hosting/DatabaseSelection.cs`):

| Start | Uten `Database__Path` | `Database__Path` peker i mappen til den ordinære |
|---|---|---|
| `dotnet run`, demo, tester | `%LOCALAPPDATA%\SameieHubDev\sameiehub-dev.db` | nektes, med mindre `--allow-ordinary-database` også gis |
| Publisert testversjon (versjon med tillegg, f.eks. `2.0.0-alpha.3`) | nektes | nektes alltid |
| Publisert ferdig versjon (f.eks. `2.0.0`) | `%LOCALAPPDATA%\SameieHub\sameiehub.db` | tillatt |

- `dotnet run -- --show-database` skriver hvilken database en start ville brukt, uten å opprette eller åpne noe. Ved vanlig start står den samme linjen i konsollen. Den fulle banen skrives bare i konsollen, ikke i loggfilen.
- Isolert database for manuell testing: `$env:Database__Path = "$env:TEMP\sameiehub-test.db"; dotnet run --project src/SameieHub.Web`.
- I utvikling og testversjoner må `Database__Path` være en vanlig filbane på maskinen. Nettverksbaner (også en stasjonsbokstav som står for en nettverksmappe), `file:`-adresser og skjulte datastrømmer (`fil.db:navn`) nektes, fordi de ikke kan sammenlignes sikkert.
- Sperren sammenligner både banen slik den er skrevet, og stedet Windows sier den fører til (`Hosting/RealFilePath.cs`). En junction, en symbolsk lenke, et kort 8.3-navn eller en `subst`-stasjon som fører til den ordinære mappen, regnes derfor som den ordinære. En databasefil med flere navn (hard lenke), en brutt lenke og et sted som ikke kan undersøkes, nektes.
- **Begrensninger:** kontrollen gjøres én gang, ved oppstart, og skal fange feil, ikke noen som bytter lenker mens programmet kjører. Lenker lagt inn **ved siden av** en egen databasefil (mappene `logs`, `restore` og `pre-migration`) kontrolleres ikke. En kopi av den ordinære databasen er en vanlig fil og godtas. Ferdige versjoner bruker banen slik den er skrevet, som før.
- **Ordinær database med vilje:** ta først en sikkerhetskopi fra programmet. `dotnet run` oppgraderer uten å ta kopi, og en oppgradert database kan ikke åpnes av den eldre versjonen. Valget finnes bare på kommandolinjen, slik at det ikke blir hengende igjen i et miljø:

```powershell
$env:Database__Path = "$env:LOCALAPPDATA\SameieHub\sameiehub.db"; dotnet run --project src/SameieHub.Web -- --allow-ordinary-database
```

- Utviklingsdatabasen kan slettes når programmet er stoppet; den lages på nytt ved neste start.
- Ny migrering: `dotnet tool restore`, deretter `dotnet ef migrations add <Navn> --project src/SameieHub.Infrastructure --output-dir Persistence/Migrations`. Ikke bruk `--startup-project`; Web-prosjektet har ikke designpakken. En migrering som er tatt i bruk, endres aldri.

## Pakkeversjoner
EF Core-pakker pinnes til 10.0.x så lenge prosjektet målretter `net10.0`.

## Demodata
Se [DEMO.md](DEMO.md): dobbeltklikk `scripts\Start-demo.cmd`, eller `.\scripts\demo.ps1 create|start|launch|reset|info`.

## Legge til et nytt felt i `HousingUnit`
Eksempel: `ParkingSpace` (tekst). Følg rekkefølgen, og skriv testen først (TDD):
1. **Test (Domain):** i `HousingUnitDetailsTests`, test normalisering og regler for feltet (og at ugyldig verdi ikke endrer noe).
2. **Domenet:** legg til `public string? ParkingSpace { get; private set; }` i `HousingUnit`, en egenskap i `HousingUnitDetails`, en lengdekonstant og en `Normalize…`-linje i `UpdateDetails` (valider først, tilordne sist). Bruk `nameof(...)` som feltnavn i feilen, fordi UI bruker det.
3. **Søk (valgfritt):** legg feltet til i `HousingUnitFilter.MatchesText`.
4. **Database:** legg ved behov mapping i `SameieHubDbContext.OnModelCreating`, og lag migrering: `dotnet ef migrations add AddParkingSpace --project src/SameieHub.Infrastructure --output-dir Persistence/Migrations`. Kontroller den genererte filen, og gi ikke-valgfrie kolonner en fornuftig standardverdi. Endre aldri en migrering som allerede er brukt.
5. **UI:** egenskap i `HousingUnitFormModel` (`From` og `ToDetails`), felt i `HousingUnitForm.razor`, melding i `HousingUnitFieldMessages`, og visning i `HousingUnitDetail.razor` (`DetailItem`).
6. **Tester:** persistenstest og bUnit-test for skjema og detaljside. Kjør `dotnet test`.
7. **Dokumentasjon:** `REQUIREMENTS.md` (regler) og `ARCHITECTURE.md` (beslutning).

## Legge til en tabell som refererer til boenheter
Gjelder `BoardCase` (M2C, gjort) og `TaskItem` (M3C, gjort).
1. Konfigurer fremmednøkkelen med `HasOne<HousingUnit>().WithMany().HasForeignKey(...).OnDelete(DeleteBehavior.Restrict)`. Ikke bruk cascade.
2. Sjekk at den genererte migreringen har `onDelete: ReferentialAction.Restrict`.
3. Skriv tester mot den ekte tabellen etter mønsteret i `BoardCaseRelationTests`: sletting av en boenhet med en tilknyttet post skal gi `HousingUnitInUseException`, og boenheten skal bestå. For en ny tabell som refererer til `BoardCases` (`TaskItem`, M3C, gjort i `TaskItemRelationTests`): tilsvarende test mot `BoardCaseInUseException`.

## Windows-modus (M8-1)
Windows-modus brukes under utvikling bare når du ber om den, og er slik det publiserte programmet kjører.

```powershell
$env:Database__Path = "$env:TEMP\sameiehub-windows-test.db"; dotnet run --project src/SameieHub.Web --no-launch-profile -- --windows-host
```

- Lytter på `127.0.0.1` med en tilfeldig port (adressen vises i vinduet), åpner nettleseren, og avslutter med Ctrl+C eller lukking av vinduet.
- `--unattended` hindrer at nettleseren åpnes og at meldingsboks vises. Bruk det i skript.
- Loggfiler ligger i `logs` ved siden av databasefilen, og en sikkerhetskopi før oppgradering i `pre-migration`.
- Bruk en egen testdatabase med `Database__Path`. Skriver du den som `--Database:Path=...` på kommandolinjen, må den stå **foran** `--windows-host`; ellers leses den som verdien til det valget og ignoreres. Demodatabasen avvises i Windows-modus (bruk `Start-demo.cmd`).
- Siden M8-3 krever Windows-modus en sesjonscookie. Programmet åpner nettleseren med en engangskode (`/start#kode`). Adressen i vinduet fungerer ikke alene. Start programmet en gang til for å åpne en ny fane. For skript: `--unattended` sammen med `--Launch:UrlFile=<fil>` (eller miljøvariabelen `Launch__UrlFile`) skriver startadressen til filen i stedet for å åpne nettleseren. Det er en testmekanisme, ikke for normal bruk. Se [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg A og C.

### Utgivelse (M8-6)
- `scripts\Get-Version.ps1` gir versjonen fra Git-taggene (`vX.Y.Z`), og `scripts\Build-Release.ps1` bygger og kontrollerer installasjonsfil, zip, SHA-256 og utkast til utgivelsesnotater i `artifacts\release\<versjon>`. Ingenting tagges eller publiseres. Hele rutinen, inkludert godkjenning: [RELEASE_PROCESS.md](RELEASE_PROCESS.md). Status: [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md). Brukerveiledning: [BRUKERVEILEDNING.md](BRUKERVEILEDNING.md).
- `scripts\Test-InterruptedUpdate.ps1 -OldSetup <gammel> -Setup <ny>` tester en oppdatering som feiler midt i og reparasjon med samme installasjonsfil.

### Avslutt og start på nytt (M8-5)
- Brukeren avslutter med «Avslutt SameieHub» nederst i menyen (bare i Windows-modus), eller starter på nytt med «Avslutt og start på nytt» på Sikkerhetskopi-siden når en gjenoppretting venter. Under `dotnet run` og i demoen vises ingen av dem.
- Testbyggingen (`Publish-Windows.ps1 -TestHooks`) har i tillegg `SameieHub.exe --restart`, som ber et kjørende program starte på nytt uten nettleser. Den bruker `Test-WindowsPackage.ps1`. Den installerte filen avviser kommandoen.
- Det nye programmet får `--restarted-after=<prosessnummer>`. Det er en intern markering som gjør at oppstarten venter på den gamle prosessen og instanssperren. Bruk den ikke selv.
- Etter gamle bygginger kan `src\SameieHub.Web\obj\Release` inneholde utdaterte stilfiler som gir en blank side når du publiserer lokalt. Slett mappen og publiser på nytt. CI bygger rent.

### Installasjonsprogram (M8-4)
```powershell
winget install JRSoftware.InnoSetup
.\scripts\Build-Installer.ps1 -Version 2.0.0-alpha.1
.\scripts\Test-Installer.ps1 -Setup <ny Setup.exe> -OldSetup <eldre Setup.exe>
.\scripts\Test-PreviewInstallerGuard.ps1
```
- **Testversjoner og vanlige versjoner:** bare en versjon med tre tall (`2.0.0`) bygges som ferdig. Alt annet bygges som testversjon, og den installeres bare der SameieHub ikke finnes fra før, eller over en installasjon en testversjon har merket. Versjon 1 har ikke noe merke og er derfor vernet. Skal en testversjon installeres på en maskin med en eldre installasjon uten merke, må den avinstalleres først (dataene beholdes).
- `Test-PreviewInstallerGuard.ps1` kontrollerer vernet, også mot installasjonsoppsettet fra taggen `v1.0.0-kodehode`. Den kompilerer kopier med en **engangsidentitet** (egen `AppId`, navn og snarvei) og en oppdiktet programfil, installerer i en midlertidig mappe og rører derfor ikke en ekte installasjon. Den trenger Inno Setup og taggen lokalt.
- `Build-Installer.ps1` publiserer programmet (uten testkrokene), kompilerer `installer\SameieHub.iss` med Inno Setup og lager `artifacts\installer\SameieHub-<versjon>-win-x64-Setup.exe` med en `.sha256`-fil. Versjonen må være som `1.2.3` eller `1.2.3-test.1`.
- Installasjonen er per bruker (ingen administrator) til `%LOCALAPPDATA%\Programs\SameieHub`, med Start-meny-snarvei og valgfri skrivebordssnarvei. Oppdatering er en ny installasjonsfil med høyere versjon (samme `AppId`). Avinstallasjon beholder alltid dataene i `%LOCALAPPDATA%\SameieHub`.
- `Test-Installer.ps1` installerer og avinstallerer på ekte (stille). Den nekter å kjøre hvis SameieHub allerede er installert for brukeren, bruker aldri den ordinære databasen og trenger `python`.
- Testbyggingen for røykprøven lages med `.\scripts\Publish-Windows.ps1 -TestHooks`. Den skal aldri installeres eller deles.
- Den publiserte filen bruker alltid beskyttet Windows-modus. `SAMEIEHUB_WINDOWS_HOST=0` virker bare i utviklingsstarten. Se [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg D.

### Windows-pakken (M8-2)
Den interne testpakken lages og kontrolleres med to skript. Pakken er en selvstendig mappe (`SameieHub.exe` og runtime), og trenger ikke .NET hos den som starter den.

```powershell
.\scripts\Publish-Windows.ps1 -Version 2.0.0-alpha.1
```

```powershell
.\scripts\Test-WindowsPackage.ps1 -Zip .\artifacts\windows\SameieHub-2.0.0-alpha.1-win-x64-test.zip
```

- Pakken legges i `artifacts\windows` (ignorert av git). Pakk ut zip-filen og dobbeltklikk `SameieHub.exe` (eller `Start-SameieHub.cmd`).
- Den publiserte filen bruker Windows-modus uten flagg. Merket legges bare på ved en self-contained bygging, så `dotnet run` og testene er uendret. Siden M8-4 kan ingenting slå modusen av i en publisert fil.
- **En ferdig versjon bruker den ordinære databasen.** En testversjon (versjon med tillegg) nekter den og starter bare med `Database__Path` satt til en egen fil, slik røykprøven gjør.
- Røykprøven bruker bare en midlertidig database og kjøres også i CI (jobben `windows-package`). Se [WINDOWS_DISTRIBUTION_PLAN.md](WINDOWS_DISTRIBUTION_PLAN.md), vedlegg B.
