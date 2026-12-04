# SameieHub: brukerveiledning (Windows)

Denne veiledningen er for deg som skal installere og bruke SameieHub på en Windows-maskin. Du trenger ikke installere .NET eller noe annet, og du trenger ikke administratorrettigheter.

> **Status:** SameieHub er en tidlig versjon. Det er ikke laget noen offentlig utgivelse ennå. Den er testet av utvikleren, men ikke av andre brukere eller på en ren maskin (se [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)). Databasen er **ikke kryptert**. Lag sikkerhetskopier, og vær forsiktig med personopplysninger (navn, telefon og e-post på eiere).

**Innhold:** [1 Installere](#1-installere) · [2 Usignert fil](#2-installasjonsfilen-er-ikke-signert-hva-det-betyr) · [3 Starte og avslutte](#3-starte-og-avslutte) · [4 Bruke programmet](#4-bruke-programmet) · [5 Sikkerhetskopi](#5-sikkerhetskopi-og-gjenoppretting) · [6 Oppdatere](#6-oppdatere) · [7 Avinstallere](#7-avinstallere-og-data) · [8 Feil](#8-hvis-noe-går-galt) · [9 Data](#9-hvor-dataene-lagres)

## 1. Installere

1. Få installasjonsfilen `SameieHub-<versjon>-win-x64-Setup.exe` **bare fra en du stoler på**, sammen med kontrollsummen (`SHA256SUMS.txt` eller `.sha256`-filen). Det finnes ingen nedlastingsside; hvordan filene bygges, står i [README](../README.md#windows-versjonen).
2. **Kontroller filen** før du kjører den (se 2 under). Det tar ett minutt.
3. Dobbeltklikk installasjonsfilen. Velg språk og trykk deg gjennom veiviseren. Programmet installeres for **din bruker** i `%LOCALAPPDATA%\Programs\SameieHub`. Du kan velge en snarvei på skrivebordet.
4. Du finner SameieHub i Start-menyen.

Vil du heller ikke installere noe, kan du pakke ut zip-filen (`SameieHub-<versjon>-win-x64.zip`) til en vanlig mappe og dobbeltklikke `SameieHub.exe`. Da får du ikke snarvei eller oppføring under «Apper».

## 2. Installasjonsfilen er ikke signert: hva det betyr

Installasjonsfilen er **ikke digitalt signert**, fordi et signeringssertifikat koster penger og ikke er anskaffet ennå. Det betyr at Windows ikke kan si hvem som har laget filen. Du kan få en advarsel:

- **«Windows beskyttet PC» (SmartScreen)** med teksten «Ukjent utgiver». Det er normalt for en usignert fil, men det er ikke et bevis for at filen er trygg.
- **Antivirusprogrammet** kan spørre eller advare.

**Slik gjør du det trygt:**

1. Kontroller at du fikk filen fra en du stoler på, og at du ventet den.
2. Sammenlign filens SHA-256 med den som står i `SHA256SUMS.txt` (eller i utgivelsesnotatene). I PowerShell:

   ```powershell
   Get-FileHash .\SameieHub-<versjon>-win-x64-Setup.exe -Algorithm SHA256
   ```

   Tallkoden (hash) må være **identisk** med den i `SHA256SUMS.txt`. En kontrollsum bekrefter bare at filen er den samme som ble bygget. Den sier ikke at utvikleren er til å stole på, og den hjelper ikke hvis kontrollsummen kom fra samme upålitelige sted som filen.
3. **Er hashen ulik, eller er du i tvil: ikke kjør filen.** Slett den, og spør den som ga deg den.
4. Bare hvis du har gjort punkt 1 og 2, kan du velge «Mer info» og «Kjør likevel» i SmartScreen. Ikke slå av SmartScreen eller antivirus, og ikke gjør unntak for hele mappen.

Når filen er signert i en senere versjon, forsvinner denne advarselen.

## 3. Starte og avslutte

- **Start:** velg SameieHub i Start-menyen. Det kommer opp et svart vindu som heter «SameieHub» (selve programmet), og nettleseren åpnes av seg selv. Du trenger ikke logge inn: programmet gir nettleseren en engangskode, og bare den nettleseren kan bruke programmet. Adressen du ser i nettleseren fungerer ikke alene hvis du kopierer den til en annen nettleser.
- **Åpne igjen:** lukket du nettleseren, men programmet kjører? Velg SameieHub i Start-menyen en gang til. Da åpnes en ny fane i programmet som allerede kjører.
- **Avslutte:** velg **«Avslutt SameieHub»** nederst i menyen i nettleseren, og bekreft. Du kan også lukke det svarte vinduet. Å lukke bare nettleseren avslutter ikke programmet.
- **Tilgangen utløper etter 8 timer.** Klikker du i en gammel fane etterpå, vises «Ingen tilgang», og det du ikke har lagret, går tapt. Velg SameieHub i Start-menyen igjen, så får du en ny fane med tilgang.
- **Versjonsnummer:** velg **«Om SameieHub»** nederst i menyen. Versjonen står også under Innstillinger > Apper > Installerte apper > SameieHub.

## 4. Bruke programmet

Alle områdene velges i menyen. **Oversikt** er forsiden og viser forfalte og åpne oppgaver, åpne styresaker, kommende saker med møtedato og status for elbillading. Knappen **+ Ny** lager en oppgave, styresak eller boenhet.

### Boenheter

1. Gå til **Boenheter** og velg **Ny boenhet**. Bare adressen er obligatorisk. **+ Legg til eier 2** gir plass til en eier til; bolignummer, seksjonsnummer, areal og lignende ligger under **Flere valg**.
2. På boenhetens side kan du **redigere**, **deaktivere** og **reaktivere**. Deaktivering beholder alt og er den anbefalte måten å skjule en boenhet på.
3. **Slett boenheten** fjerner den og eieropplysningene permanent. Det går ikke når styresaker, oppgaver eller en lader viser til den.

### Styresaker

1. Gå til **Styresaker** og velg **Ny styresak**. Velg om saken gjelder hele sameiet eller en boenhet.
2. Fra saken kan du **starte behandlingen**, **registrere vedtak** (med vedtaksdato), **avslutte** og **gjenåpne**.
3. Møtedatoen på en sak er bare en registrert dato. SameieHub sender ingen innkallinger.
4. En sak som oppgaver eller møter viser til, kan ikke slettes.

### Oppgaver

1. Gå til **Oppgaver** og velg **Ny oppgave**, eller lag den fra en styresak eller boenhet. Kategori (generell eller vedlikehold), prioritet og styresak ligger under **Flere valg**.
2. Hurtigvalgene viser åpne, forfalte og fullførte oppgaver. En oppgave er forfalt når fristen er passert og den ikke er fullført.
3. Velg **Marker som fullført**, eller **Gjenåpne oppgaven** hvis du angrer.

### Elbillading

1. Gå til **Elbillading** og velg **Opprett ladeanlegg**. Hovedmåleren lages samtidig.
2. Velg **Ny lader**: én per boenhet, med undermåler i sikringsskap 1 eller 2.
3. Under **Ny avlesning** skriver du målerstandene slik målerne viser dem (ikke forbruket). Den første avlesningen blir startverdien. La et felt stå tomt hvis måleren ikke ble lest av; skriv 0 bare når måleren viser 0.
4. **Avstemming** sammenligner hovedmålerens forbruk med summen av undermålernes for en periode. Mangler en avlesning, vises det hva som mangler.
5. Feil avlesning rettes eller slettes fra målerens **avlesningshistorikk**. Du må skrive en begrunnelse. Gamle verdier ligger i **Endringshistorikk** nederst, der en slettet avlesning også kan gjenopprettes (fra versjon 2). Målerstander kan ha inntil seks desimaler.

SameieHub beregner ikke strømregning og henter ingen data fra laderne.

### Møter

1. Gå til **Møter** og velg **Nytt møte**. Fyll inn tittel, type (styremøte eller årsmøte/sameiermøte) og dato.
2. På møtesiden legger du til **agendapunkter** og **deltakere**. Under hvert punkt kan du skrive referat og legge til **forslag og vedtak** med resultat og stemmetall. Punkter flyttes med **Opp** og **Ned**.
3. Etter møtet velger du **Marker som gjennomført**, fyller ut det samlede referatet og velger **Godkjenn referatet**.
4. Et godkjent møte er **låst**. Må noe rettes, velger du **Gjenåpne møtet**. Den godkjente versjonen beholdes, og neste godkjenning lager en ny.
5. For et vedtatt forslag kan du velge **Lag oppfølgingsoppgave**. Oppgaven vises under **Oppgaver**.

Planlagte møter kan avlyses. Bare planlagte og avlyste møter som aldri har vært godkjent, kan slettes. SameieHub sender ingen innkallinger og skriver ikke ut referater.

## 5. Sikkerhetskopi og gjenoppretting

- **Lage sikkerhetskopi:** gå til **Sikkerhetskopi** i menyen og velg «Lag og last ned sikkerhetskopi». Du får én fil (`.db`) med alle dataene, også møtene, i nedlastingsmappen. Flytt den til et trygt sted, gjerne på en annen disk. Filen er ikke kryptert og inneholder personopplysninger: ikke send den i vanlig e-post eller legg den i en delt mappe. Lag en kopi jevnlig, og alltid før du gjenoppretter eller oppdaterer.
- **Gjenopprette:** under **Sikkerhetskopi**, åpne «Gjenopprett fra sikkerhetskopi», velg filen, les sammenligningen mellom dagens data og kopien, og bekreft. Gjenopprettingen er da **klargjort, men ikke gjennomført**. Velg **«Avslutt og start på nytt»**: programmet lukkes og starter igjen av seg selv, og gjenopprettingen gjennomføres under oppstarten. Du ser resultatet på forsiden. Starter ikke programmet igjen, starter du det fra Start-menyen. Dataene du hadde før blir liggende i mappen `restore`. Du kan avbryte frem til omstarten.

## 6. Oppdatere

1. Lag en sikkerhetskopi (punkt 5).
2. Kjør den nye installasjonsfilen (etter at du har kontrollert den, punkt 2). Kjører SameieHub, spør installasjonen om den skal be programmet avslutte på en trygg måte. Svar ja. Programmet avsluttes aldri med makt.
3. Start SameieHub. Er databasen fra en eldre versjon, oppgraderes den ved første oppstart, og det legges en kopi i `pre-migration`.

Dataene røres ikke av selve installasjonen. Programmet har ingen automatisk oppdatering.

En **testversjon** (versjonsnummer med tillegg, for eksempel `2.0.0-alpha.3`) nekter å installere over en vanlig versjon, og sier at ingenting er endret. Bruk den vanlige versjonen til dine egne data.

**Gikk oppdateringen i stykker** (strømbrudd, avbrutt, en feilmelding)? Programmappen kan da være ufullstendig, men **dataene dine er uberørt**. Kjør **samme installasjonsfil en gang til**. Det reparerer programmet.

## 7. Avinstallere og data

- **Avinstallere:** Innstillinger > Apper > Installerte apper > SameieHub > Avinstaller. Du får beskjed om hvor dataene ligger. **Dataene slettes ikke.** Installerer du SameieHub på nytt, finner det dataene igjen.
- **Beholde dataene:** gjør ingenting. Vil du flytte dem til en annen maskin, bruk en sikkerhetskopi (punkt 5).
- **Fjerne dataene helt:** lag først en sikkerhetskopi hvis du kan trenge dem. Avslutt SameieHub, og slett mappen `%LOCALAPPDATA%\SameieHub`. Det kan ikke angres.

## 8. Hvis noe går galt

- **Programmet starter ikke:** det vises en melding som forklarer hva som skjedde. Typiske meldinger:
  - «SameieHub kjører allerede»: se etter vinduet «SameieHub» i oppgavelinjen.
  - «Databasen er laget av en nyere versjon»: du har startet en eldre versjon enn den som sist brukte databasen. Installer den nyeste versjonen. Ikke rediger eller slett databasefilen.
  - «En gjenoppretting ble avbrutt og ikke kunne fullføres trygt»: ingenting er slettet. Se «Hvis gjenopprettingen står uavklart» i [ARCHITECTURE.md](ARCHITECTURE.md), og få hjelp.
  - «Databasen kunne ikke oppgraderes»: meldingen sier hvor kopien fra før oppgraderingen ligger (`pre-migration`). Ikke slett den.
  - «En annen utgave av SameieHub holder på å oppgradere databasen»: vent til den er ferdig, og start på nytt.
  - «Databasen har en lås etter en databaseoppgradering, og SameieHub kan ikke bevise at den er etterlatt»: se «Fjerne en etterlatt migreringslås» nedenfor.
  - «… den er i bruk av et annet program»: lukk andre programmer som bruker databasen, eller start PC-en på nytt, og prøv igjen.
  - «Oppgraderingen av databasen ble ikke ferdig innen tidsgrensen»: lukk andre programmer som bruker databasen, og start på nytt. Er databasen svært stor, kan grensen økes for én start, her til 30 minutter: `& "$env:LOCALAPPDATA\Programs\SameieHub\SameieHub.exe" --Database:MigrationTimeoutMinutes=30`
- **Nettleseren viser «Ingen tilgang»:** adressen virker bare i nettleseren programmet selv åpnet. Velg SameieHub i Start-menyen for å åpne en ny fane.
- **Hente fram en eldre tilstand:** bruk en sikkerhetskopi (punkt 5). Filene i `pre-migration` er også gyldige sikkerhetskopier fra før en oppgradering: du kan velge en av dem under «Gjenopprett fra sikkerhetskopi». SameieHub ruller aldri tilbake databasen automatisk.
- **Få hjelp:** ha klart versjonsnummeret (punkt 3), meldingen du fikk, og de siste loggfilene i `%LOCALAPPDATA%\SameieHub\logs`. Loggene inneholder ikke personopplysninger, men se gjennom dem før du sender dem. Send ikke databasen eller sikkerhetskopier. Kontaktinformasjon og dokumentasjon: [github.com/rmk062026/SameieHub](https://github.com/rmk062026/SameieHub).

### Fjerne en etterlatt migreringslås

Gjør dette bare når SameieHub ber om det. Rediger aldri databasen selv.

1. **Start PC-en på nytt.** Da arbeider ingen andre programmer med databasen.
2. Ikke start SameieHub eller utviklerverktøy ennå.
3. Åpne PowerShell og kjør:

   ```powershell
   & "$env:LOCALAPPDATA\Programs\SameieHub\SameieHub.exe" --remove-migration-lock
   ```

4. Programmet tar først en sikkerhetskopi i `pre-migration` (`sameiehub-before-lock-removal-…`), fjerner låsen og forteller hvor kopien ligger. Er databasen i bruk, fjernes ingenting.
5. Start SameieHub på vanlig måte.

## 9. Hvor dataene lagres

Alt lagres lokalt på maskinen din, ingenting sendes til internett. Mappen er `%LOCALAPPDATA%\SameieHub` (skriv det i adresselinjen i Filutforsker):

| Fil eller mappe | Innhold |
|---|---|
| `sameiehub.db` | Selve databasen med alle dataene dine |
| `logs\` | Loggfiler (uten personopplysninger) som hjelper ved feil |
| `pre-migration\` | En kopi av databasen fra rett før en oppgradering av databasen (de tre siste) |
| `restore\` | Dataene du hadde før en gjenoppretting |

Installasjon, oppdatering og avinstallasjon **endrer ikke** denne mappen.
