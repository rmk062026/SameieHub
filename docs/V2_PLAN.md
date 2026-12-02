# SameieHub 2.0 – utviklingsplan

**Status 2. desember 2026: forslag til godkjenning. Ingenting i planen er implementert.**

SameieHub videreutvikles fra Kodehode-innleveringen til et administrasjonssystem for Rinddalen Sameie, med mulighet for flere sameier senere. Innleveringen er bevart som taggen `v1.0.0-kodehode`. Den og tilhørende Release skal aldri flyttes eller endres.

## Innhold

1. [Kort oppsummert](#1-kort-oppsummert)
2. [Hva som finnes](#2-hva-som-finnes)
3. [Hva som mangler](#3-hva-som-mangler)
4. [Strømavregning](#4-strømavregning)
5. [Integrasjon med Ladeavlesning](#5-integrasjon-med-ladeavlesning)
6. [Datamodell](#6-datamodell)
7. [Migreringsstrategi](#7-migreringsstrategi)
8. [Teststrategi](#8-teststrategi)
9. [Pilot og sikkerhet](#9-pilot-og-sikkerhet)
10. [Arkitektur for videre vekst](#10-arkitektur-for-videre-vekst)
11. [Milepæler](#11-milepæler)
12. [Risikoer](#12-risikoer)
13. [Beslutninger som krever godkjenning](#13-beslutninger-som-krever-godkjenning)

## 1. Kort oppsummert

- **Ingen omskriving.** Lagdelingen beholdes, og `Domain` har ingen pakkeavhengigheter.
- **Først beskytte dataene, så avregne.** Utviklingsdatabasen skilles fra den ordinære, og korreksjoner av avlesninger får historikk, før det bygges noe økonomisk.
- **Avregningen bruker bare målte verdier.** Ingen estimering, ingen fordeling av hovedmålerens differanse, og avsluttede avregninger endres aldri.
- **Mobilappen undersøkes før noe bestemmes.** Første integrasjon foreslås som filimport uten nettverk.
- **Ekte data brukes først når pilotsjekklisten er oppfylt.**

## 2. Hva som finnes

### 2.1 Elbillading, målere og avstemming

| Del | Hvor | Hva den gjør | Gjenbruk |
|---|---|---|---|
| Anlegg | `ChargingFacility` | ett anlegg, forventet 8 undermålere (konstant) | beholdes |
| Lader | `EvCharger` | én per boenhet, status, produsent, modell | beholdes |
| Måler | `Meter` | hovedmåler eller undermåler (sikringsskap 1 eller 2) | utvides |
| Avlesning | `MeterReading` | tidspunkt (UTC), akkumulert kWh som `decimal` med 3 desimaler | utvides |
| Regler | `MeterHistory` | kronologi, intervaller, forbruk mellom to tidspunkter med 24 timers toleranse | **direkte** |
| Avstemming | `ChargingReconciler` | hovedmåler minus sum undermålere; ufullstendig gir ingen differanse | **direkte** |
| Avlesningssett | `ChargingService.RegisterReadingSetAsync` | alle målere i én transaksjon, felles tidspunkt, manglende er aldri null | **direkte** som grunnlag for runder |
| Lagring | `EfChargingRepositories` | transaksjoner, unik (måler, tidspunkt), sjekk mot negativ kWh | utvides |

Forbruk lagres aldri; det regnes ut fra avlesningene. Det er riktig utgangspunkt for avregningen.

### 2.2 Boenheter, ladere og møter

- `HousingUnit`: adresse, enhetsnummer, seksjonsnummer, type, areal, to eierfelt, aktiv/inaktiv. Sletting stoppes når noe viser til enheten.
- Lader knyttes til boenhet med en unik indeks. Boenheten kan ikke byttes etterpå.
- Møter: møtedeltakere (`MeetingAttendee`) er fritekst (navn, rolle, oppmøte, stemmerett) uten kobling til boenhet.
- Møtereferater lagres som uforanderlige versjoner (`MeetingMinutesVersion`, JSON-kopi). Samme prinsipp passer for avsluttede avregninger.

### 2.3 Lagring, backup og gjenoppretting

- EF Core 10 mot SQLite, sju migreringer, kortlivede kontekster, fremmednøkler slått på. `decimal` lagres eksakt som tekst, så **summering og sortering av beløp må gjøres i C#**, ikke i SQL.
- Sikkerhetskopi: én `.db`-fil med alle tabeller (nye tabeller følger med automatisk), laget med SQLites online backup og kontrollert før den får endelig navn.
- Gjenoppretting: forberedes mens programmet kjører, utføres ved neste oppstart med journal. Den gamle databasen flyttes til side. Eldre kopier oppgraderes, nyere avvises.
- Oppgradering: i Windows-modus tas kopi i `pre-migration` før migrering (tre beholdes). **`dotnet run` oppgraderer den ordinære databasen uten kopi.**
- Det finnes ingen nedgradering, ingen planlagt sikkerhetskopi og ingen kryptering.

### 2.4 Tilgang og Windows-distribusjon

- Windows-modus lytter bare på `127.0.0.1`, tilfeldig port, engangskode (60 s) og økt (8 t). Fremmed `Origin` og `Host` avvises. Loggeren skriver ikke unntaksmeldinger.
- Tilgangsvernet skiller ikke mellom brukere. Alle med tilgang til Windows-kontoen kan lese databasefilen.
- Installasjon per bruker (Inno Setup), usignert, ikke prøvd på ren maskin eller med annen Windows-bruker.
- Versjonen kommer fra Git-tagger. **En pushet tag `v*` starter `Release build`.**

### 2.5 Kan Domain deles med et API senere?

Ja, i hovedsak. `Domain` målretter bare `net10.0`, tjenestene avhenger av repository-grensesnitt, og tiden kommer fra `TimeProvider`. Et API kan referere `Domain` og `Infrastructure` slik `Web` gjør. Det som må bygges ut, står i [kapittel 10](#10-arkitektur-for-videre-vekst).

## 3. Hva som mangler

| Mangel | Konsekvens | Tas i |
|---|---|---|
| `dotnet run` bruker den ordinære databasen | utvikling på samme PC kan oppgradere pilotdata, og den installerte versjonen vil da nekte å åpne dem | V2-0 |
| `MeterReading.Correct` overskriver, og sletting fjerner raden | gammel verdi, tidspunkt og begrunnelse går tapt | V2-1 |
| Ingen stabile ID-er (bare `int`) | en app kan ikke peke trygt på en måler; etter gjenoppretting kan samme `int` bli brukt om noe annet | V2-2 |
| Avlesningsrunde er ikke lagret | en runde er bare avlesninger med likt tidspunkt | V2-2 |
| Ingen målerbytte | unik indeks på lader og på hovedmåler tillater ikke en ny måler | V2-3 |
| Ingen fakturaer, priser eller avregninger | ingen kostnad per lader | V2-4 til V2-6 |
| Ingen importkilde eller importhistorikk | dobbeltregistrering kan bare stoppes av (måler, tidspunkt) | I1 |
| Eierskap uten historikk | eierskifte overskriver forrige eier | senere |
| Ett anlegg og 8 undermålere er låst (sjekkregel `Id = 1`, konstant) | greit for Rinddalen, hindrer flere anlegg i samme database | senere |
| Ingen brukere, roller, endringslogg eller samtidighetskontroll | må på plass før flere brukere | senere |
| Ingen kryptering eller automatisk sikkerhetskopi | må løses med rutiner før ekte data | V2-P |

## 4. Strømavregning

### 4.1 Faste regler

1. Alle penger, priser og kWh er `decimal`.
2. Manglende avlesninger estimeres aldri. En lader uten start- eller sluttavlesning får ikke noe beløp.
3. Differansen mellom hovedmåler og undermålere fordeles aldri automatisk på laderne.
4. Ladeforbruk (undermålerne) og øvrig forbruk vises hver for seg.
5. En avsluttet avregning endres eller slettes aldri. En rettelse er en ny avregning som viser til den gamle, med begrunnelse.
6. Det lages ikke utsendelse av faktura, betalingsoppfølging eller bankintegrasjon.

### 4.2 Fakturaperiode og avlesningsperiode

Fakturaen gjelder gjerne en kalendermåned, mens avlesningene tas når noen er der.

| Alternativ | Vurdering |
|---|---|
| **A. Avregn mellom to avlesningsrunder, og hent prisen per kWh fra fakturaen** | **Anbefales.** Alt forbruk er målt. Avviket i datoer og i kWh vises og må kommenteres. |
| B. Fordel kWh etter antall dager for å treffe fakturaperioden | Forkastes: det er estimering. |
| C. Les av på fakturaperiodens grenser | God rutine som minsker avviket under A, men kan ikke kreves. |
| D. Timesverdier fra nettselskapet | Ekstern integrasjon, utenfor denne fasen. |

Med A velger brukeren en **startrunde** og en **sluttrunde**. Avregningen bruker nøyaktig de avlesningene, uten å lete innen en toleranse.

- Neste avregning starter der forrige sluttet. Samme måleintervall kan aldri avregnes to ganger.
- Mangler en lader avlesning i en runde, kan intervallet fra forrige til neste faktiske avlesning avregnes samlet senere. Det er målt, men kan strekke seg over to prisperioder. Prisen velges da manuelt med begrunnelse, og forbruket deles ikke opp.
- Brukeren ser alltid: fakturaperiode, avlesningsperiode, antall dager utenfor, kWh på faktura og kWh på hovedmåleren.

### 4.3 Beregning

Foreslått modell, som må bekreftes mot de virkelige fakturaene (beslutning B3 og B4):

1. Hver fakturalinje har en kategori: **forbruksavhengig** (strøm, energiledd, avgifter per kWh, eventuell strømstøtte som negativt beløp), **fast** (fastledd, kapasitetsledd, abonnement) eller **annet**.
2. Pris per kWh for en faktura = sum forbruksavhengige linjer / fakturert kWh. Leverandør og nettselskap har hver sin faktura; prisene legges sammen. Prisen beholdes med 6 desimaler.
3. Beløp for en lader = målt kWh × pris, rundet til øre (`MidpointRounding.AwayFromZero`).
4. Faste kostnader fordeles ikke på laderne før styret har vedtatt en regel.
5. Resten vises som **ikke fordelt**: fakturabeløp minus sum ladere. Den kan romme øvrig forbruk, tap, faste ledd, manglende avlesninger og avrunding, og kalles ikke «fellesforbruk» før det er avklart hva hovedmåleren måler (B2).

Regneeksempel med fiktive tall: forbruksavhengig 1 500,00 kr for 1 000 kWh gir 1,500000 kr/kWh. En lader med 83,456 kWh får 125,184 → **125,18 kr**.

Beløp registreres inkludert merverdiavgift, slik de står på fakturaen (forutsetter at sameiet ikke er mva-registrert, B3).

### 4.4 Livsløp

```mermaid
stateDiagram-v2
    [*] --> Utkast
    Utkast --> Utkast: beregnes på nytt
    Utkast --> [*]: slettes
    Utkast --> Avsluttet: alle ladere beregnet eller utelatt med begrunnelse
    Avsluttet --> Erstattet: ny revisjon avsluttes
    Avsluttet --> Annullert: med begrunnelse
```

Hver linje har en av tre tilstander: **beregnet**, **mangler avlesning** (ingen beløp) eller **utelatt** (med begrunnelse). En avregning med «mangler avlesning» kan ikke avsluttes før linjen enten får avlesningene eller utelates bevisst.

Ved avslutning kopieres alt som er brukt inn i avregningen: avlesningsverdier og tidspunkter, priser, fakturabeløp og boenhetens adresse og seksjonsnummer. Rettes en avlesning senere, står avregningen uendret og merkes **«underlaget er endret»**. Eiernavn kopieres ikke.

## 5. Integrasjon med Ladeavlesning

Det finnes en egen mobilapp for manuell avlesning av hovedmåleren og åtte undermålere. **Teknologien, lagringen og dataformatet er ukjent**, og appens prosjekt er ikke åpnet eller endret i dette arbeidet.

### 5.1 Undersøkelse først (I0, ingen kode)

- Hvor ligger prosjektet, og får det leses?
- Teknologi, plattform og hvordan den distribueres til telefonen.
- Hvor lagres avlesninger, og finnes eksport i dag?
- Hvordan identifiseres målerne, og hva er en «runde»?
- Tidssone og format for tidspunkt og desimaltall.
- Hvem bruker appen, og lagrer den personopplysninger eller bilder?
- Kan en avlesning rettes eller slettes i appen?

Resultatet er et kort notat med anbefalt vei, til godkjenning.

### 5.2 Krav til utveksling, uavhengig av teknologi

| Tema | Forslag |
|---|---|
| Stabile ID-er | hver måler får en GUID (`PublicId`) i SameieHub som appen lagrer; serienummer vises som kontroll for brukeren |
| Runder | appen gir hver runde og hver avlesning en GUID på telefonen |
| Tidspunkt | ISO 8601 med forskyvning, for eksempel `2027-01-31T08:15:00+01:00`; lagres som UTC |
| Tall | kWh som tekst med punktum, tolkes som `decimal` |
| Format | JSON med `schemaVersion`, kilde, enhets-ID, runde og avlesninger |
| Offline | appen lagrer alt lokalt og sender når det finnes forbindelse; en sending kan alltid gjentas |
| Idempotens | samme avlesnings-ID med samme innhold hoppes over; nytt revisjonsnummer behandles som korreksjon; annen ID for samme måler og tidspunkt er en **konflikt** brukeren avgjør |
| Korreksjoner | sendes som ny revisjon med begrunnelse; gammel verdi beholdes i historikken |
| Kontroll | forhåndsvisning før import; hele filen lagres eller ingenting; brudd på kronologien vises og overstyres aldri |
| Slettinger | en sletting i appen sletter aldri automatisk i SameieHub |

### 5.3 Trinnvis vei

| Trinn | Hva | Nettverk |
|---|---|---|
| **I1. Filimport** | appen eksporterer en fil, brukeren importerer den i SameieHub | ingen; ingen porter åpnes |
| **I2. Synkronisering over internett** | telefonen sender til et mellomledd på internett, og SameieHub henter derfra med en utgående forbindelse | PC-en tar aldri imot innkommende trafikk |

Valg for I2 (tas senere, B14):

| Alternativ | Fordel | Ulempe |
|---|---|---|
| Brukerens egen skymappe som postkasse | ingen server å drifte | svakere kontroll med autentisering og levering |
| Liten egen mottakstjeneste | enhetsregistrering, tilbakekalling, kvittering | drift, kostnad og databehandleravtale |
| Sentral SameieHub-API | sluttmålet | forutsetter brukere og sentral database |

Minstekrav til autentisering i I2: bare HTTPS, paring av hver enhet, eget tilbakekallbart token per enhet lagret i telefonens sikre lager, ingen hemmeligheter i kode eller repo, og begrensning av størrelse og hyppighet. Ingenting av dette implementeres nå.

## 6. Datamodell

Navnene er forslag. Eksisterende tabeller beholdes.

```mermaid
erDiagram
    Meter ||--o{ MeterReading : har
    Meter ||--o{ MeterReadingRevision : historikk
    ReadingRound |o--o{ MeterReading : samler
    PowerInvoice ||--|{ PowerInvoiceLine : har
    ChargingSettlement ||--o{ SettlementInvoice : bruker
    PowerInvoice ||--o{ SettlementInvoice : inngår
    ChargingSettlement ||--|{ SettlementLine : har
    Meter ||--o{ SettlementLine : gjelder
    ChargingSettlement |o--o| ChargingSettlement : erstatter
    ImportBatch ||--o{ ImportedReading : inneholder
```

### 6.1 Endringer i eksisterende tabeller

| Tabell | Nye felt | Milepæl |
|---|---|---|
| `Meters` | `PublicId` (GUID, unik), `SerialNumber` (valgfri) | V2-2 |
| `Meters` | `RetiredAt`; unike indekser gjelder bare målere i drift | V2-3 |
| `MeterReadings` | `PublicId` (GUID, unik), `ReadingRoundId` (valgfri), `Source` (`Manual`, `Import`) | V2-2 |

### 6.2 Nye tabeller

| Tabell | Hovedfelt | Regler | Milepæl |
|---|---|---|---|
| `MeterReadingRevisions` | `ReadingPublicId`, `MeterId`, `RevisionNumber`, `ChangeKind` (`Corrected`, `Deleted`), gammel `ReadAt`, `Kwh`, `Notes`, `ChangedAt`, `Reason` | bare tillegg; ingen fremmednøkkel til avlesningen, siden den kan være slettet | V2-1 |
| `ReadingRounds` | `PublicId`, `ReadAt`, `Source`, `Notes`, `CreatedAt` | migreringen samler eksisterende avlesninger med nøyaktig likt tidspunkt i samme runde; nye enkeltavlesninger følger samme regel | V2-2 |
| `PowerInvoices` | `Supplier`, `InvoiceNumber`, `InvoiceDate`, `PeriodFrom`, `PeriodTo` (datoer), `Kwh`, `TotalAmount`, `Notes` | unik (leverandør, nummer); låst når den brukes i en avsluttet avregning | V2-4 |
| `PowerInvoiceLines` | `Description`, `Category`, `Amount`, `Kwh` (valgfri) | summen av linjene må være lik totalen | V2-4 |
| `ChargingSettlements` | `Status`, `StartRoundId`, `EndRoundId`, `UnitPrice`, `MainMeterKwh`, `SubMeterKwh`, `AllocatedAmount`, `UnallocatedAmount`, `Comment`, `FinalizedAt`, `ReplacesSettlementId`, `ChangeReason`, `Revision` | uforanderlig etter avslutning, bortsett fra statusen «erstattet»/«annullert» | V2-5, V2-6 |
| `SettlementInvoices` | avregning, faktura, kopi av beløp, kWh og periode | | V2-5 |
| `SettlementLines` | `MeterId`, kopi av adresse og seksjonsnummer, start og slutt (avlesningens `PublicId`, tidspunkt, kWh), `Kwh`, `UnitPrice`, `Amount`, `State`, `Reason` | ingen overlappende intervaller per måler blant gjeldende avsluttede avregninger | V2-5 |
| `ImportBatches` | `Source`, `SchemaVersion`, `FileHash`, `ImportedAt`, antall nye, hoppet over og avviste | | I1 |
| `ImportedReadings` | `ExternalId`, `ExternalRevision`, `ReadingPublicId`, `ContentHash` | unik (kilde, ekstern ID, revisjon) | I1 |

Alle fremmednøkler settes til `Restrict`, som i dag.

## 7. Migreringsstrategi

- Én migrering per milepæl. Brukte migreringer endres aldri.
- Nye tabeller og kolonner legges til; ingen kolonner fjernes i versjon 2.0.
- **GUID på eksisterende rader må fylles med SQL i migreringen** før den unike indeksen lages, ellers får alle samme standardverdi. Formatet må være det EF Core leser, og testes.
- Endring av indekser og sjekkregler kan gjøre at SQLite bygger tabellen på nytt. Det testes med fremmednøkler slått på og med data i alle tabeller.
- **Fast oppgraderingstest:** en database med skjemaet fra `v1.0.0-kodehode` og fiktive data oppgraderes til nyeste, og alle verdier sammenlignes etterpå.
- En sikkerhetskopi fra versjon 1 skal kunne gjenopprettes i versjon 2.
- Versjon 1 kan ikke åpne en database fra versjon 2. Se [9.2](#92-tilbake-til-forrige-versjon).

## 8. Teststrategi

Prinsippene i [TESTING.md](TESTING.md) videreføres: test først for forretningsregler, fakes i domenetester, ekte SQLite-filer i integrasjonstester, bUnit for sidene, og bare fiktive data.

| Område | Må dekkes |
|---|---|
| Historikk | korreksjon og sletting lager revisjon i samme transaksjon; feil midt i gir ingen endring |
| Beregning | håndregnede eksempler; avrunding; negativ linje; 0 kWh på faktura; sum fordelt + ikke fordelt = fakturabeløp |
| Ingen estimering | manglende start, slutt og begge gir ingen beløp; hovedmålerens differanse havner aldri på en lader |
| Perioder | avvik vises; samme intervall kan ikke avregnes to ganger; målerbytte; norsk sommer- og vintertid |
| Uforanderlighet | avsluttet avregning kan ikke endres via tjeneste eller repository; korrigert avlesning endrer ikke tallene |
| Import | samme fil to ganger; delvis overlapp; endret innhold med samme ID; konflikt; ukjent måler; ukjent `schemaVersion`; avbrutt import |
| Oppgradering og gjenoppretting | fra versjon 1; gammel sikkerhetskopi; nye tabeller med i kopien |
| Arkitektur | `Domain` får ingen nye avhengigheter |

Windows-skriptene og CI beholdes. Manuelle prøver (ren maskin, gjenopprettingsøvelse) føres i en sjekkliste med dato og resultat.

## 9. Pilot og sikkerhet

### 9.1 Kontrolliste før ekte sameiedata

Alle punktene er **åpne**. De er praktiske tiltak, ikke juridisk rådgivning; styret bør kontrollere personvernkravene mot Datatilsynets veiledning.

**Personvern og dataminimering**
- [ ] Sameiet (styret) er pekt ut som ansvarlig for opplysningene, og hvem som har tilgang er skrevet ned.
- [ ] Formål og behandlingsgrunnlag er skrevet ned, og eierne er informert.
- [ ] Bare nødvendige felt fylles ut. Notatfelt brukes ikke til sensitive opplysninger.
- [ ] Rutine for innsyn, retting og sletting. Merk: godkjente referatversjoner og avsluttede avregninger er bygget for ikke å endres, så det må bestemmes hvor lenge de oppbevares og hvordan et slettekrav behandles.
- [ ] Ingen ekte navn, målernummer eller fakturaer i repoet, i tester, i skjermbilder eller i samtaler med AI-verktøy. Repoet er offentlig (B11).

**Tilgang og kryptering**
- [ ] Egen Windows-konto med passord og automatisk skjermlås.
- [ ] Diskkryptering (BitLocker) er slått på, og gjenopprettingsnøkkelen oppbevares et annet sted (B8).
- [ ] Windows og nettleser holdes oppdatert.
- [ ] Det er avklart hvem som får tilgang hvis den ansvarlige er borte.

**Sikkerhetskopier og gjenoppretting**
- [ ] Fast rutine: ukentlig, etter hver avlesningsrunde, og før hver oppdatering.
- [ ] Minst to steder, hvorav ett utenfor PC-en, og alltid kryptert.
- [ ] Antall kopier og når de slettes er bestemt.
- [ ] **Gjenoppretting er øvd** på en annen maskin eller konto, med kontroll av at tallene stemmer.
- [ ] Alle brukere vet hva de gjør ved en uavklart gjenoppretting.

**Installasjon og oppdatering**
- [ ] Prøvd på ren Windows uten .NET (virtuell maskin eller Windows Sandbox): installasjon, bruk, sikkerhetskopi, gjenoppretting, oppdatering, avinstallasjon.
- [ ] Prøvd med en annen Windows-bruker, og i Edge og Firefox.
- [ ] Signering av installasjonsfilen er vurdert. Usignert fil krever kontroll av SHA-256 og gir trolig SmartScreen-advarsel.
- [ ] Pilot-PC-en får bare versjoner fra `Release build`, aldri `dotnet run` mot pilotdatabasen.
- [ ] Hver oppdatering prøves først på en kopi av databasen.

**Feil**
- [ ] Kontaktperson og framgangsmåte ved feil.
- [ ] Logger kontrolleres for personopplysninger før de deles.
- [ ] Papir eller regneark beholdes parallelt til to avregninger er kontrollert for hånd.

### 9.2 Tilbake til forrige versjon

**Dagens løsning kan ikke garantere dette uten datatap.** Programmet nekter å åpne en database fra en nyere versjon, og det finnes ingen nedgradering.

Foreslått regel (B9):

1. Prøv oppgraderingen på en kopi først.
2. Ta en manuell sikkerhetskopi før oppdatering (i tillegg til `pre-migration`).
3. Kontroller programmet **før** nye data registreres. Da kan man gå tilbake ved å installere forrige versjon og gjenopprette kopien, uten å miste noe.
4. Er nye data registrert, rettes feilen med en ny, høyere versjon. Går man likevel tilbake, må alt registrert etter oppgraderingen føres inn på nytt.

En eksport av avlesninger, fakturaer og avregninger til lesbare filer reduserer risikoen og foreslås i V2-6.

## 10. Arkitektur for videre vekst

Ingenting her implementeres i de første milepælene.

| Mål | Forslag | Hva må bygges ut |
|---|---|---|
| Flere sameier | **én database per sameie** | valg av database per sameie; `Domain` og sjekkregelen om ett anlegg kan stå |
| Sentral database | PostgreSQL bak samme repository-grensesnitt | egne migreringer, flytteverktøy, ny backup, tilpasning av datotid, `decimal` og feiloversettelse |
| Brukere og roller | ASP.NET Core Identity i nettlaget | autorisasjon ved tjenestegrensen, «hvem gjorde det» i historikken |
| Flere samtidige brukere | versjonsfelt og konflikthåndtering | regler som i dag «leser, kontrollerer, lagrer» må beskyttes med transaksjoner |
| Nettbasert SameieHub | dagens Blazor-sider hostet sentralt | HTTPS, innlogging, drift, overvåking |
| PWA og offline | avlesning offline hører hjemme i mobilappen eller en egen klient mot et API | API-prosjekt; Interactive Server virker ikke uten forbindelse |
| Seksjonseiere | egen, smal visning av egne data | eierskap med historikk, streng tilgangskontroll |
| Leverandøradministrasjon | egen applikasjon | oppretter sameier og brukere, uten innsyn i innhold som standard |

**Regler allerede nå, så veien holdes åpen:** forretningsregler legges i `Domain`; nye rader som kan utveksles får GUID; ingen SQLite-spesifikke antakelser i `Domain`; tid lagres som UTC.

**Ingen omskriving foreslås.** Det SQLite-spesifikke (backup, gjenoppretting, oppgradering, feiloversettelse og migreringer) ligger allerede i `Infrastructure`. Nye prosjekter, lag, grensesnitt og pakker foreslås først når en milepæl trenger dem, og krever godkjenning.

## 11. Milepæler

Hver milepæl krever godkjenning, har egen gren og pull request, består `dotnet build`, `dotnet test` og CI, og avsluttes med kontrollrapport.

```mermaid
flowchart LR
    V0[V2-0 Grunnlag] --> V1[V2-1 Historikk]
    V1 --> V2[V2-2 ID-er og runder]
    V2 --> V3[V2-3 Målerbytte]
    V2 --> V4[V2-4 Fakturaer]
    V4 --> V5[V2-5 Avregningsutkast]
    V5 --> V6[V2-6 Avslutning og revisjon]
    V1 --> P[V2-P Pilotklargjøring]
    I0[I0 Undersøke appen] --> I1[I1 Filimport]
    V2 --> I1
    I1 --> I2[I2 Synkronisering]
```

**Anbefalt rekkefølge:** V2-0 → I0 (kan gå samtidig) → V2-1 → V2-P → V2-2 → V2-4 → V2-5 → V2-6 → V2-3 → I1. V2-3 flyttes fram hvis en måler skal byttes. I2 vurderes etter at I1 har vært i bruk.

**Pilot:** veikartet sier fra januar 2027. Ekte data bør ikke registreres før V2-0, V2-1 og V2-P er godkjent. Det er ikke gjort noe tidsestimat; rekker de ikke, forskyves piloten heller enn at kravene fjernes.

| Milepæl | Innhold | Akseptansekriterier |
|---|---|---|
| **V2-0 Grunnlag** | utviklingsstart bruker egen utviklingsdatabase; versjonsnummer for 2.0; fast oppgraderingstest fra versjon 1 | `dotnet run` kan ikke endre `%LOCALAPPDATA%\SameieHub` uten uttrykkelig valg; Windows-versjonen bruker samme sted som før; oppgraderingstesten er grønn |
| **V2-1 Avlesningshistorikk** | revisjoner ved korreksjon og sletting, krav om begrunnelse, visning i målerhistorikken | ingen vei i programmet endrer en avlesning uten revisjon; transaksjonen er testet mot SQLite; sikkerhetskopi inneholder historikken |
| **V2-2 ID-er og runder** | `PublicId` og serienummer på målere, `PublicId` og kilde på avlesninger, lagrede runder | alle gamle rader får unik GUID; GUID overlever sikkerhetskopi og gjenoppretting; avlesningssett lager en runde, og gamle avlesninger får runde etter likt tidspunkt; avstemmingen gir samme tall som før |
| **V2-3 Målerbytte** | ta en måler ut av drift og sette inn ny, med slutt- og startverdi | historikken beholdes; avstemming over et bytte regner begge intervallene og aldri på tvers av målerne |
| **V2-4 Strømfakturaer** | registrere, vise og rette fakturaer med linjer og perioder | linjesum må stemme med total; duplikat avvises; alle beløp er `decimal` og overlever omstart uendret |
| **V2-5 Avregningsutkast** | velge runder og fakturaer, beregne per lader, vise avvik og ikke fordelt | håndregnede eksempler stemmer til øret; manglende avlesning gir ingen beløp; ingen differanse fordeles; periodeavvik vises |
| **V2-6 Avslutning og revisjon** | avslutte, erstatte, annullere; utskriftsvennlig oversikt og eksport | avsluttet avregning kan ikke endres eller slettes; revisjon krever begrunnelse; dobbel avregning av et intervall stoppes; «underlaget er endret» vises |
| **V2-P Pilotklargjøring** | gå gjennom [9.1](#91-kontrolliste-før-ekte-sameiedata), skrive pilotrutiner | alle punkter er utført eller uttrykkelig akseptert som risiko, med dato; gjenoppretting er øvd |
| **I0 Undersøke appen** | kartlegging av Ladeavlesning, uten endringer | notat med teknologi, data, anbefalt vei og spørsmål |
| **I1 Filimport** | importformat, forhåndsvisning, importhistorikk, eventuelt eksport fra appen | samme fil to ganger gir ingen nye rader; konflikter overskriver aldri; alt eller ingenting |
| **I2 Synkronisering** | egen plan og sikkerhetsvurdering først | besluttes senere |

## 12. Risikoer

| Risiko | Konsekvens | Tiltak |
|---|---|---|
| Utvikling og pilot på samme PC | pilotdata oppgraderes eller ødelegges | V2-0 først; sett `Database__Path` til da |
| Feil i beregningen | feil beløp mellom naboer | håndregnede tester, manuell kontroll av to første avregninger |
| Fakturaene passer ikke modellen | omarbeiding av V2-4 og V2-5 | avklare B2–B4 med anonymiserte eksempler før V2-4 |
| Hovedmåleren måler mer enn lading | «ikke fordelt» misforstås | avklare B2; nøytrale betegnelser |
| Én PC, én person | tap av data eller tilgang | sikkerhetskopier utenfor PC-en, stedfortreder |
| Offentlig repo | ekte opplysninger publiseres | bare fiktive data; avgjøre B11 |
| Pushet `v*`-tag | starter utgivelsesbygg; endrer versjonsnumre | tagger lages bare av eieren etter godkjenning |
| Versjon 2 installeres over versjon 1 (samme `AppId`) | databasen oppgraderes, og veien tilbake er begrenset | regelen i 9.2 |
| Mobilappen er ukjent | integrasjonen kan bli dyrere enn antatt | I0 før løfter |
| For stor satsing på plattform tidlig | avregningen forsinkes | kapittel 10 holdes utenfor milepælene |

## 13. Beslutninger som krever godkjenning

| Nr. | Spørsmål | Anbefaling | Trengs før |
|---|---|---|---|
| B0 | Godkjennes planen og rekkefølgen? | ja, eventuelt med endringer | all kode |
| B1 | Hvem skriver koden i versjon 2? | Claude Code implementerer godkjente milepæler og forklarer; du kan reservere deler, for eksempel avregningsreglene | V2-0 |
| B2 | Måler hovedmåleren bare ladeanlegget, eller også annet? | må avklares | V2-4 |
| B3 | Hvilke fakturaer kommer (strøm, nett), hvilke linjer, og er sameiet mva-registrert? | vis anonymiserte eksempler | V2-4 |
| B4 | Hvordan fordeles faste ledd, kapasitetsledd og strømstøtte? | vedtas av styret; til da fordeles faste ledd ikke | V2-5 |
| B5 | Metode ved avvik mellom periodene? | alternativ A | V2-5 |
| B6 | Avrunding til øre per lader, rest vist som ikke fordelt? | ja | V2-5 |
| B7 | Skal avlesninger fortsatt kunne slettes? | ja, med begrunnelse og historikk | V2-1 |
| B8 | Kryptering i piloten? | BitLocker og krypterte kopier; databasekryptering krever ny pakke og nøkkelhåndtering | V2-P |
| B9 | Godtas regelen for tilbakegang i 9.2, med den begrensningen den har? | ja | V2-P |
| B10 | Egen utviklingsdatabase som standard ved `dotnet run`? | ja | V2-0 |
| B11 | Skal repoet fortsatt være offentlig, og med hvilken lisens? | vurder privat repo før piloten | V2-P |
| B12 | Versjonsnumre: `2.0.0-alpha.N`, og beholde `AppId` så versjon 2 oppdaterer versjon 1? | ja; tag først etter egen godkjenning | V2-0 |
| B13 | Hvor ligger Ladeavlesning-prosjektet, og får det leses? | oppgi mappen | I0 |
| B14 | Mellomledd for synkronisering, kostnad og databehandler? | utsettes til etter I1 | I2 |
