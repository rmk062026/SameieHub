# SameieHub – prosjektregler for Claude Code

Lokalt administrasjonsprogram for et lite sameie (selveide boliger i tomannsboliger). Kodehode-innlevering, men også et brukbart produkt og porteføljeprosjekt. Eieren lærer C#/.NET: koden, arkitekturen og testene skal være forståelige og forklares.

## Utvikling etter Kodehode (SameieHub 2.0, fra 2. desember 2026)
Gjelder nå, og går foran reglene lenger nede der de er uforenlige. Plan: `docs/V2_PLAN.md`.

### Mål og retning
- Praktisk bruk i Rinddalen Sameie; senere eventuelt flere sameier. Windows-PC for administrasjon og mobilappen Ladeavlesning for avlesning, med sikker synkronisering over internett uten krav om samme Wi-Fi.
- Korrekt strømavregning og mobilintegrasjon prioriteres.

### Godkjenning
- Milepælene M0–M7 i `docs/V2_PLAN.md`. **Ingenting implementeres før eieren har godkjent milepælen.** STOPP ved slutten og lever kontrollrapport. (M-numrene i avsnittet «Milepælbasert arbeid» er historikk fra v1.0.)
- Beregningsregler, datalagring og synkroniseringsarkitektur avgjøres av eieren.
- Claude Code implementerer godkjente milepæler og forklarer arbeidet (beslutning B1, 2. desember 2026).
- Hver milepæl får egen gren og pull request. Ingen fletting til `main`, ingen tag og ingen Release uten uttrykkelig godkjenning. En pushet `v*`-tag starter `Release build`.
- Ingen nye NuGet-pakker, prosjekter, lag eller eksterne tjenester uten godkjenning. Ingen åpne nettverksporter.

### Vern av historikk og data
- Taggen `v1.0.0-kodehode` og tilhørende Release skal **aldri** flyttes, endres eller slettes.
- Historikken om eierens egen kode og AI-bruken bevares (dette dokumentet, `docs/MY_CONTRIBUTIONS.md`, `docs/PROJECT_OWNERSHIP_AND_AI.md`, `docs/MEETING_STUDENT_TASK.md`, `docs/historikk/`). Den omskrives ikke.
- Opphavsreglene under «Opphav til kode (eier og AI)» gjelder all videre kode.
- `MeetingStatusRules.cs` og testene endres ikke uten rapport og godkjenning. Eksisterende domeneregler og testdekning bevares.
- Ordinær database, demodatabase og målerhistorikk endres ikke. Utvikling og testing bruker alltid en isolert database: `dotnet run` bruker utviklingsdatabasen, og `--allow-ordinary-database` brukes aldri av Claude.
- Repoet er offentlig: ingen ekte navn, målerstander, målernummer, fakturaer eller andre sameiedata i repo, tester, seed-data eller logger.

### Strømavregning
- `decimal`; ingen estimering av manglende avlesninger; ingen automatisk fordeling av hovedmålerens differanse; fellesforbruk og ladeforbruk hver for seg; godkjente avregninger overskrives aldri; ingen fakturautsendelse eller bankintegrasjon.

### Ladeavlesning
- Eget prosjekt (`Documents\ProjectsX\Ladeavlesning`). Det er lest for kartlegging 2. desember 2026. Endringer der krever egen godkjenning. Nøkler, passordfiler, sikkerhetskopier og databaser åpnes ikke.

## Mål og avgrensninger
*Gjaldt v1.0 (Kodehode-innleveringen).*

- Fire områder i v1.0: Dashboard, Boenheter, Styresaker, Oppgaver (vedlikehold er en kategori av oppgaver).
- Entiteter: `HousingUnit`, `BoardCase`, `TaskItem` (datamodell avklares i `docs/ARCHITECTURE.md` før implementasjon).
- Utenfor v1.0: økonomi, flere brukere/innlogging, dokumentarkiv, ekstern tilgang, flere sameier, eksterne integrasjoner.
- Én lokal bruker, ingen separat API, ingen Docker, ingen skyhosting, ingen avansert autentisering.
- Må kunne kjøres uten Visual Studio, .NET SDK og internett. Backup/gjenoppretting av SQLite er obligatorisk før v1.0.
- Personopplysninger (eiernavn, telefon, e-post): bare i lokal database; aldri i logger, tester, seed-data eller commits. Bruk fiktive testdata.

## Teknologi og arkitektur
- C#, .NET 10, Blazor Web App (Interactive Server), SQLite + EF Core, xUnit, GitHub Actions. Windows lokalt.
- Prosjekter (se `docs/ARCHITECTURE.md`): `Domain` (entiteter, enums, repository-interfaces, forretningsregler; ingen EF/SQLite/Blazor) ← `Infrastructure` (DbContext, repositories, migreringer) ← `Web` (UI, DI, oppstart). `Tests` refererer alle.
- Ingen nye prosjekter, lag, interfaces, abstrakte klasser eller DTO-er uten forklarbar hensikt og godkjenning. Repository Pattern kun når det gir konkret nytte.

## Kodekonvensjoner
- Engelske navn i kode. Nullable reference types, async/await for I/O, korte metoder med ett ansvar.
- `.editorconfig` er gjeldende. Validering og feilhåndtering ved systemgrenser.
- Enkel, idiomatisk og konsekvent C# som en fersk C#-utvikler kan forstå, feilsøke og videreutvikle: tydelige `if`/`else`, `foreach` fremfor kompleks LINQ, små klasser og metoder, klare navn. Ikke kunstig dårlig kode, og ingen overengineering, unødvendige mellomlag eller avansert syntaks for syns skyld.
- `try/catch` kun der feilen faktisk kan håndteres (brukerhandling, filer, database). Ingen tomme `catch` og ingen catch-og-kast-videre uten grunn. Bruk presise unntakstyper og tydelige feilmeldinger.
- Selvforklarende kode fremfor kommentarer. XML-dokumentasjon kun når den tilfører noe signaturen ikke viser (kontrakt, begrensning, sideeffekt, uvanlig oppførsel). Vanlige kommentarer kun for *hvorfor*. Ingen TODO- eller undervisningskommentarer i ferdig kode.
- Undervisning gis i samtalen eller i `docs/`, ikke som kommentarer i C#-filene. Lengre arkitekturforklaringer hører hjemme i `docs/`.
- Terminologi: dette er et sameie (ikke borettslag).

## Test og kvalitet
- TDD for testbar forretningslogikk: test først → bekreft feil av riktig årsak → implementer → grønn → refaktorer. Ingen kunstige commits for å simulere TDD.
- Enhetstester med fake repositories; integrasjonstester mot SQLite. Se `docs/TESTING.md`.
- Før commit: `dotnet build` og `dotnet test` uten feil.

## GitHub
- Repo: `rmk062026/SameieHub`, branch `main`. Før første endring og før hver push: sjekk `git status`, branch, remote, lokal git-identitet (`rmk062026` / `rmk062026@gmail.com`) og `gh api user --jq .login`. Feil konto/remote → STOPP.
- Ikke endre global git-konfig. Aldri force-push.
- Conventional Commits (`feat:`, `fix:`, `test:`, `docs:`, `refactor:`, `chore:`, `ci:`). Hyppige, meningsfulle commits.
- Aldri commit databasefiler, personopplysninger, hemmeligheter, binærfiler eller backuper.

## Dokumentasjon
- Hold `README.md` og `docs/` (REQUIREMENTS, ARCHITECTURE, UI_DESIGN, TESTING, DEVELOPMENT) oppdatert i samme endring som koden. Dokumenter beslutninger med alternativer og begrunnelse. Mermaid for diagrammer.

## Læring (obligatorisk)
- Forklaringer på norsk; kode på engelsk.
- Claude implementerer all kode i godkjent milepæl; ingen studentoppgaver som stopper utviklingen. Eieren lærer gjennom forklaringer, kodegjennomgang og egne øvelser utenfor utviklingsflyten (gis kun på forespørsel). **Unntak: møteadministrasjonen (se under).**
- Etter hver deloppgave: kort forklaring (hva ble laget, hvem har ansvar for hva, hvordan klassene samarbeider, viktige C#-konsepter, hvor i prosjektet koden finnes) med eksempler fra faktisk kode. Ingen lange teoriforelesninger.

## Unntak: møteadministrasjonen (MM0–MM11)
*Historikk fra Kodehode-prosjektet. Reglene om opphav til kode gjelder fortsatt.*

Går foran reglene over om hvem som skriver koden. Plan: `docs/MEETING_MODULE_IMPLEMENTATION_PLAN.md`. Krav: `docs/MEETING_REQUIREMENTS.md`.

### Tidsbegrenset unntak til innleveringen (godkjent 1. desember 2026, gjelder til fredag 4. desember 2026)
Går foran punktene under om hvem som skriver koden.
- Claude kan implementere hoveddelen av møtemodulen, men **hvert trinn krever uttrykkelig godkjenning**. Godkjent 1. desember: MM0 (krav og datamodell), grenen, utkast til pull request, grunntyper og kontrakt. Godkjent 1. desember etter studentens commit `73240b1`: implementering av resten av modulen på `feature/meeting-management` i avgrensede milepæler med build, tester og CI. Studentens statusregler og tester endres ikke uten at det rapporteres først. Ingen Release eller tag.
- **Studentens reserverte del** (Claude skal ikke implementere den eller testene til den): regler for statusoverganger, validering av gyldige og ugyldige overganger, redigeringsvern for godkjente møter, og tilhørende xUnit-tester. Kontrakt: `docs/MEETING_STUDENT_TASK.md`. Resten av modulen skal bruke denne koden, uten midlertidig erstatningslogikk eller testunntak.

### Vanlige regler for modulen
- Prosjekteieren er hovedutvikler og skriver produksjonskoden selv (domene, tjenester, repositories, EF Core, Blazor og tester), med ChatGPT som veileder: teori, avgrensede oppgaver, kodegjennomgang og feilsøking.
- Claude Code kan kartlegge eksisterende kode, skrive dokumentasjon og gjennomføre avtalte kontroller.
- Claude implementerer **ikke** noe i møtemodulen uten uttrykkelig godkjenning.
- Reglene om tester, sikkerhet, kvalitet og GitHub gjelder fortsatt.
- Branch: MM1–MM11 implementeres på `feature/meeting-management` (opprettes først når eieren ber om det). MM0 og dokumentasjonsendringer kan gjøres på `main`.

### Opphav til kode (eier og AI)
Skill mellom selvskrevet kode og AI-generert implementasjon når det er praktisk mulig.
- Kode eieren skriver selv, committes normalt uten AI-medforfatter.
- Kode Claude implementerer, ligger i egne commits og merkes med `Co-Authored-By` der det er reelt medforfatterskap. Den nevnes i kontrollrapporten.
- Kode ChatGPT genererer og eieren kopierer direkte inn, dokumenteres også som AI-bidrag (for eksempel i commit-meldingen).
- Veiledning, forklaringer og vanlig feilsøkingshjelp gjør ikke i seg selv AI til medforfatter.

## Milepælbasert arbeid
- Jobb kun innen godkjent milepæl; STOPP ved slutten og vent på uttrykkelig godkjenning før neste. Avslutt hver milepæl med kontrollrapport (struktur, endrede filer, build/test-resultater, CI-status lokalt vs. GitHub, commits, feil, begreper, kontrollspørsmål).
- M0 fundament (gjort) · M1 Boenheter · M2 Styresaker · M3 Oppgaver/vedlikehold · M4 Dashboard · M5 Backup/gjenoppretting og pakking for lokal kjøring. Planen kan justeres med eierens godkjenning.
