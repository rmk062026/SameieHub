# SameieHub 2.0 – utviklingsplan

**Status 7. desember 2026:** M0 er godkjent, og **M1 (trygt grunnlag) er ferdig og flettet til `main`**; se [M1-status](#m1-status). **M2a er ferdig og flettet til `main`**; se [M2a-status](#m2a-status). **M2b er ferdig og flettet til `main`**; se [M2b-status](#m2b-status). **M2c er ferdig og flettet til `main`**; se [M2c-status](#m2c-status). **M2d (avlesningsrunder) er ferdig og flettet til `main`** (pull request 12); se [M2d-status](#m2d-status). **M3a (strømfakturaer: domene, lagring og migrering) er implementert og venter på gjennomgang.** M3-modellen er godkjent for implementering på grunnlag av fiktive testeksempler; validering mot reelle anonymiserte fakturaer gjenstår før pilot og før økonomiske oppgjør. Se [M3-plan](#m3-plan) og [M3a-status](#m3a-status). M4–M7 er ikke påbegynt. Integrasjonen med Ladeavlesning er utdypet i [LADEAVLESNING_INTEGRATION.md](LADEAVLESNING_INTEGRATION.md), som også har kravene til [M2](#m2--krav). Kartleggingen i kapittel 2 beskriver koden slik den var før M1.

SameieHub videreutvikles fra Kodehode-innleveringen til praktisk bruk i Rinddalen Sameie. Innleveringen er bevart som taggen `v1.0.0-kodehode`. Den og tilhørende Release skal aldri flyttes eller endres.

**Valgt retning:** en Windows-PC for administrasjon, kombinert med mobilappen Ladeavlesning. Målet er sikker synkronisering over internett, uten krav om samme Wi-Fi.

## Innhold

1. [Kort oppsummert](#1-kort-oppsummert)
2. [Kartlegging av SameieHub](#2-kartlegging-av-sameiehub)
3. [Kartlegging av Ladeavlesning](#3-kartlegging-av-ladeavlesning)
4. [Strømavregning](#4-strømavregning)
5. [Datamodell](#5-datamodell)
6. [Synkroniseringskontrakt](#6-synkroniseringskontrakt)
7. [API og autoritativ datakilde](#7-api-og-autoritativ-datakilde)
8. [Sikkerhetsplan](#8-sikkerhetsplan)
9. [Migreringsstrategi](#9-migreringsstrategi)
10. [Teststrategi](#10-teststrategi)
11. [Milepæler M0–M7](#11-milepæler-m0m7)
12. [Videre vekst](#12-videre-vekst)
13. [Risikoer](#13-risikoer)
14. [Beslutninger som krever godkjenning](#14-beslutninger-som-krever-godkjenning)

## 1. Kort oppsummert

- **Ingen omskriving.** Lagdelingen beholdes, og `Domain` har ingen pakkeavhengigheter.
- **Begge programmene er .NET 10.** Ladeavlesning er en MAUI Blazor Hybrid-app for Android med en egen kjernedel, og har allerede GUID-er og et versjonert JSON-format.
- **Første integrasjon kan gjøres uten å endre appen:** SameieHub importerer appens eksisterende sikkerhetskopifil.
- **Avregningen bruker bare målte verdier.** Ingen estimering, ingen automatisk fordeling av hovedmålerens differanse, og godkjente avregninger endres aldri.
- **Anbefalt synkronisering:** databasen på PC-en forblir fasit, og en liten administrert HTTPS-tjeneste er bare postkasse mellom mobil og PC.
- **Ekte personopplysninger i SameieHub** krever først sikkerhetsnivå P1.

## 2. Kartlegging av SameieHub

### 2.1 Elbillading, målerhistorikk og avstemming

| Del | Hvor | Hva den gjør | Gjenbruk |
|---|---|---|---|
| Anlegg | `ChargingFacility` | ett anlegg, forventet 8 undermålere (konstant) | beholdes; konstanten erstattes i M2 |
| Lader | `EvCharger` | én per boenhet, status, produsent, modell | beholdes |
| Måler | `Meter` | hovedmåler eller undermåler (sikringsskap 1 eller 2) | utvides |
| Avlesning | `MeterReading` | tidspunkt (UTC), akkumulert kWh, `decimal`, høyst 3 desimaler | utvides |
| Regler | `MeterHistory` | kronologi, intervaller, forbruk mellom tidspunkter med 24 timers toleranse | **direkte** |
| Avstemming | `ChargingReconciler` | hovedmåler minus sum undermålere; ufullstendig gir ingen differanse | **direkte** |
| Avlesningssett | `ChargingService.RegisterReadingSetAsync` | alle målere i én transaksjon, manglende er aldri null | **direkte** som grunnlag for runder |
| Lagring | `EfChargingRepositories` | transaksjoner, unik (måler, tidspunkt), sjekk mot negativ kWh | utvides |

Forbruk lagres aldri; det regnes ut fra avlesningene.

### 2.2 Boenheter og møter

- `HousingUnit`: adresse, enhets- og seksjonsnummer, type, areal, to eierfelt, aktiv/inaktiv. Ingen eierhistorikk. Sletting stoppes når noe viser til enheten.
- Lader knyttes til boenhet med en unik indeks. Boenheten kan ikke byttes etterpå.
- Møtedeltakere (`MeetingAttendee`) er fritekst uten kobling til boenhet.
- Referater lagres som uforanderlige versjoner (`MeetingMinutesVersion`). Samme prinsipp passer for godkjente avregninger.

### 2.3 EF Core, migreringer og backup

- EF Core 10 mot SQLite, sju migreringer, kortlivede kontekster, fremmednøkler på. `decimal` lagres eksakt som tekst, så **beløp summeres og sorteres i C#**, ikke i SQL.
- Sikkerhetskopi: én `.db`-fil med alle tabeller (nye følger med), laget med SQLites online backup og kontrollert.
- Gjenoppretting: forberedes mens programmet kjører og utføres ved neste oppstart, med journal. Den gamle databasen flyttes til side. Eldre kopier oppgraderes, nyere avvises.
- Oppgradering: Windows-modus tar kopi i `pre-migration` (tre beholdes). **`dotnet run` oppgraderer den ordinære databasen uten kopi.**
- Ingen nedgradering, planlagt sikkerhetskopi eller kryptering.

### 2.4 Tilgang og Windows-distribusjon

- Windows-modus lytter bare på `127.0.0.1`, tilfeldig port, engangskode (60 s) og økt (8 t). Fremmed `Origin` og `Host` avvises. Loggeren skriver ikke unntaksmeldinger.
- Det er ingen brukere. Den som har Windows-kontoen, har dataene.
- Installasjon per bruker (Inno Setup), usignert, ikke prøvd på ren maskin eller med annen Windows-bruker.
- Versjonen kommer fra Git-tagger. **En pushet tag `v*` starter `Release build`.**

### 2.5 Gjenbruk i et API

`Domain` målretter bare `net10.0`, tjenestene avhenger av repository-grensesnitt, og tiden kommer fra `TimeProvider`. Et API kan referere `Domain` og eventuelt `Infrastructure` slik `Web` gjør.

### 2.6 Hva som mangler

| Mangel | Konsekvens | Tas i |
|---|---|---|
| `dotnet run` bruker den ordinære databasen | utvikling kan oppgradere ekte data, og den installerte versjonen nekter da å åpne dem | M1 |
| Korreksjon overskriver, sletting fjerner raden | gammel verdi og begrunnelse går tapt | M2 |
| Bare `int`-ID-er | appen kan ikke peke trygt på en måler | M2 |
| Avlesningsrunde lagres ikke | en runde er bare avlesninger med likt tidspunkt | M2 |
| Unik indeks på lader og hovedmåler | målerbytte er ikke mulig | M2 |
| Åtte undermålere og to sikringsskap med fire i hvert er forutsatt | et anlegg med færre ladere får aldri en fullstendig avstemming | M2 |
| Korreksjonsskjemaet fjerner sekundene i lesetidspunktet | en rettelse av verdien flytter også tidspunktet | M2 |
| Ingen fakturaer, priser, avregninger eller godkjenning | ingen kostnad per lader | M3, M4 |
| Ingen importhistorikk | dobbeltregistrering stoppes bare av (måler, tidspunkt) | M5 |
| Ingen brukere, roller eller samtidighetskontroll | kreves før flere brukere | senere |
| Ingen kryptering eller automatisk sikkerhetskopi | må løses før ekte data | M6 |

## 3. Kartlegging av Ladeavlesning

Kildekoden ligger lokalt i `Documents\ProjectsX\Ladeavlesning`. Den ble **bare lest**; ingenting ble bygget, kjørt eller endret. Signeringsnøkkel, passordfiler, sikkerhetskopifiler og databaser ble ikke åpnet.

### 3.1 Teknologi og struktur

| Prosjekt | Innhold |
|---|---|
| `Ladeavlesning.Core` | `net10.0`, domenemodell, regler, eksport og backupformat |
| `Ladeavlesning.App` | Blazor WebAssembly/PWA, lagrer i IndexedDB |
| `Ladeavlesning.Android` | .NET 10 MAUI Blazor Hybrid, gjenbruker sidene |
| `Ladeavlesning.Persistence` | SQLite: hele datasettet som én JSON-rad med revisjonsnummer |
| `Ladeavlesning.Tests` | xUnit; appens egen verifikasjon oppgir 37 beståtte (ikke kjørt her) |

### 3.2 Datastruktur

| Type | Felt |
|---|---|
| `Meter` | `Id` (GUID), `Number`, `DisplayName`, `IsActive`, `Notes`, `SortOrder`, `MeterType` (`Common`, `Charger`) |
| `ReadingSession` | `Id` (GUID), `ReadingDate` (dato, kan mangle), `CreatedAt`, `Note`, `Status` (`Draft`, `Completed`), `IsHistoricalSeed`, kopi av målerne |
| `Reading` | `Id` (GUID), `MeterId`, `ReadingSessionId`, `ReadingValueKwh` (`decimal`), `ReadingDate`, `CreatedAt`, `Note`, `LowerValueConfirmed`, `OptionalPhotoReference` (ikke i bruk) |
| `AppData` | `SchemaVersion` = 1, `ExportedAt`, listene over og `Settings`; også formatet på JSON-sikkerhetskopien |

Fullførte runder kan ikke endres i appen. Det er høyst ett utkast. Import i appen erstatter alle data. Dagens format har **ikke** serienummer, fullføringstidspunkt, revisjonsnummer, slettemerke eller anleggs-ID, og appen kan ikke legge til eller slette målere.

### 3.3 Forskjeller som integrasjonen må løse

| Forskjell | Konsekvens | Foreslått håndtering |
|---|---|---|
| Målernes GUID lages av appens startdata, og SameieHub har bare `int` | ingen felles ID i dag | kobling bekreftet av brukeren, lagret i SameieHub med gyldighetsperiode |
| Et målerbytte skjer under samme GUID i appen | en fast kobling kan ikke uttrykke byttet | tidsavgrensede koblinger til hver sin fysiske måler |
| Ingen anleggs-ID, og målersettet er laget for ett anlegg | andre anlegg kan ikke settes opp i appen | se [integrasjonsdesignet](LADEAVLESNING_INTEGRATION.md#119-ladeavlesning-og-andre-anlegg) |
| Avlesningen har dato og `CreatedAt`, men ikke et eget lesetidspunkt | `CreatedAt` settes når verdien først lagres | bruk `CreatedAt` når den faller på rundens dato (norsk tid), ellers må brukeren bekrefte tidspunktet |
| Hver avlesning i en runde har sitt eget tidspunkt | SameieHub behandler likt tidspunkt som en runde | runden lagres som egen post (M2) |
| Den historiske startrunden har ingen dato | kan ikke importeres uten å dikte opp en dato | brukeren oppgir dato, eller runden utelates |
| Lavere målerstand kan bekreftes i appen | SameieHub avviser den | vises som konflikt; mulig målerbytte |
| Ubegrenset antall desimaler | SameieHub tillater tre | rundes aldri; seks desimaler fra M2a (I3). Flere blokkeres til brukeren har valgt, og originalen bevares |
| Fullførte runder kan ikke korrigeres | feil må rettes i SameieHub | korreksjon i appen krever endring der (M7) |
| Android-appen har ingen nettverkstillatelse | ingen synkronisering i dag | legges til først i M7 |

### 3.4 Funn som bør håndteres uavhengig av planen

- **Prosjektet er ikke under versjonskontroll.** En feil eller disktap kan ikke rulles tilbake. Anbefaling: privat Git-repo (B12).
- **Startdataene i kildekoden inneholder ekte personnavn og målerstander.** Legges prosjektet i et offentlig repo, publiseres de. De er ikke gjengitt i dette repoet.
- Signeringsnøkkelen og passordfilene ligger bare lokalt. Mistes de, kan den installerte appen ikke oppdateres uten avinstallering, som sletter dataene på telefonen.
- Androids automatiske sikkerhetskopi er slått av. Eneste kopi er den manuelle JSON-eksporten.

## 4. Strømavregning

### 4.1 Faste regler

1. Penger, priser og kWh er `decimal`. Målerverdier rundes aldri; de støttes med inntil seks desimaler fra M2a.
2. Manglende avlesninger estimeres aldri og regnes aldri som null. Uten start og slutt får laderen ikke noe beløp. Forbruk regnes aldri på tvers av to fysiske målere.
3. Differansen mellom hovedmåler og undermålere fordeles aldri automatisk på laderne.
4. Ladeforbruk og fellesforbruk behandles hver for seg.
5. En godkjent avregning endres eller slettes aldri. En rettelse er en ny revisjon med begrunnelse.
6. Ingen utsendelse av faktura, betalingsoppfølging eller bankintegrasjon.

### 4.2 Fakturaperiode og avlesningsperiode

| Alternativ | Vurdering |
|---|---|
| **A. Avregn mellom to avlesningsrunder, og hent prisen per kWh fra fakturaen** | **Anbefales.** Alt forbruk er målt. Avvik i datoer og kWh vises og må kommenteres. |
| B. Fordel kWh etter antall dager | Forkastes: det er estimering. |
| C. Les av på fakturaperiodens grenser | God rutine som minsker avviket under A, men kan ikke kreves. |
| D. Timesverdier fra nettselskapet | Ekstern integrasjon, utenfor planen. |

Med A velger brukeren startrunde og sluttrunde, og avregningen bruker nøyaktig de avlesningene.

- Neste periode starter der forrige sluttet. Samme måleintervall avregnes aldri to ganger.
- Mangler en lader avlesning i en runde, kan intervallet fra forrige til neste faktiske avlesning avregnes samlet senere. Det er målt, men kan strekke seg over to prisperioder. Prisen velges da manuelt med begrunnelse, og forbruket deles ikke opp.
- Fakturaperiode, avlesningsperiode, antall dager utenfor, kWh på faktura og kWh på hovedmåler vises alltid.

### 4.3 Beregning

Forslag som må bekreftes mot virkelige fakturaer (B3, B4):

1. Hver fakturalinje får en kategori: **forbruksavhengig** (strøm, energiledd, avgifter per kWh, eventuell strømstøtte som negativt beløp), **fast** (fastledd, kapasitetsledd, abonnement) eller **annet**.
2. Pris per kWh for en faktura = sum forbruksavhengige linjer / fakturert kWh, beholdt med 6 desimaler. Prisene fra strøm- og nettfaktura legges sammen.
3. Beløp per lader = målt kWh × pris, rundet til øre (`MidpointRounding.AwayFromZero`).
4. Faste kostnader fordeles ikke på laderne før styret har vedtatt en regel.
5. Beløp registreres slik dokumentet oppgir dem. Totalbeløp inkl. mva er det som alltid lagres; beløp ekskl. mva, mva-beløp og mva-sats er valgfrie og beregnes eller gjettes aldri (D3, se [M3-plan](#m3-plan)).

Regneeksempel med fiktive tall: 1 500,00 kr forbruksavhengig for 1 000 kWh gir 1,500000 kr/kWh. En lader med 83,456 kWh får 125,184 → **125,18 kr**.

### 4.4 Fellesforbruk og det som ikke fordeles

Avregningen viser alltid hver for seg:

| Post | Hva | Fordeles på laderne |
|---|---|---|
| Ladeforbruk | målt på undermålerne | ja |
| Differanse | hovedmåler minus sum undermålere | **nei, aldri automatisk** |
| Faste kostnader | faste fakturalinjer | bare etter vedtatt regel |
| Avrunding og prisavvik | resten opp til fakturabeløpet | nei |

Appen kaller hovedmåleren «Felles». Det må avklares om den bare måler ladeanlegget, eller også annet fellesforbruk (B2). Til det er avklart, brukes betegnelsen **ikke fordelt**, ikke «fellesforbruk», om differansen. En eventuell fordeling av fellesforbruk på boenhetene er en egen, uttrykkelig vedtatt regel og ikke del av ladeavregningen.

### 4.5 Godkjenning og korreksjon

```mermaid
stateDiagram-v2
    [*] --> Utkast
    Utkast --> Utkast: beregnes på nytt
    Utkast --> [*]: slettes
    Utkast --> TilKontroll: alle ladere beregnet eller utelatt med begrunnelse
    TilKontroll --> Utkast: returnert med kommentar
    TilKontroll --> Godkjent: godkjent og låst
    Godkjent --> Erstattet: ny revisjon godkjennes
    Godkjent --> Annullert: med begrunnelse
```

- Hver linje er **beregnet**, **mangler avlesning** (ingen beløp) eller **utelatt** (med begrunnelse).
- Ved godkjenning kopieres avlesningsverdier, tidspunkter, priser, fakturabeløp og boenhetens adresse og seksjonsnummer. Eiernavn kopieres ikke.
- Hver handling logges med tidspunkt, navn skrevet av brukeren (det finnes ingen innlogging), kommentar og eventuelt henvisning til styrevedtak.
- Rettes en avlesning senere, står avregningen uendret og merkes **«underlaget er endret»**.

## 5. Datamodell

Forslag; ingenting implementeres nå. Eksisterende tabeller beholdes. Alle fremmednøkler er `Restrict`.

```mermaid
erDiagram
    Meter ||--o{ MeterReading : har
    Meter ||--o{ MeterReadingRevision : historikk
    Meter ||--o{ MeterExternalId : kobles
    ChargingFacility ||--o{ FacilitySetup : "erklært antall"
    ReadingRound |o--o{ MeterReading : samler
    PowerInvoice ||--|{ PowerInvoiceLine : har
    SettlementPeriod ||--|{ Settlement : revisjoner
    Settlement ||--|{ SettlementPriceBasis : prisgrunnlag
    PowerInvoice ||--o{ SettlementPriceBasis : kilde
    Settlement ||--|{ SettlementLine : ladere
    Settlement ||--o{ SettlementCommonItem : "ikke ladeforbruk"
    Settlement ||--o{ SettlementEvent : godkjenning
    ImportBatch ||--o{ ImportedReading : inneholder
```

### 5.1 Endringer i eksisterende tabeller

| Tabell | Nytt | Milepæl |
|---|---|---|
| `Meters` | én rad per fysisk måler: `PublicId` (GUID, unik; **M2a**), `SerialNumber` (valgfri), `InstalledAt`, `RetiredAt`; unike indekser gjelder bare målere i drift; sikringsskap uten fast antall | M2 |
| `MeterReadings` | `PublicId` (GUID, unik), `DeletedAt`, inntil seks desimaler og unik (måler, tidspunkt) bare for avlesninger som ikke er slettet (**M2a**); `ReadingRoundId` (valgfri) og `Source` (`Manual`, `Import`, `Sync`) senere | M2 |

### 5.2 Nye tabeller

| Tabell | Hovedfelt | Regler | Milepæl |
|---|---|---|---|
| `MeterReadingRevisions` (korreksjonshistorikk) | `ReadingId`, `ReadingPublicId`, `MeterId`, `RevisionNumber`, `ChangeKind` (`Corrected`, `Deleted`, `Restored`), gammel `ReadAt`, `Kwh`, `Notes`, `ChangedAt`, `Reason` | bare tillegg; avlesningen slettes bare logisk og fjernes aldri permanent (B8) | M2a |
| `ReadingRounds` | `PublicId`, `Date`, `Source`, `Notes`, `CreatedAt` | hver avlesning beholder sitt eget tidspunkt; migreringen samler gamle avlesninger med nøyaktig likt tidspunkt | M2 |
| `PowerInvoices` (strømfakturaer) | utkast, ikke låst; se [M3-plan](#m3-plan) | bare tillegg i historikken; rettes med revisjon og begrunnelse eller korreksjonsdokument; låses først av M4 | M3 |
| `PowerInvoiceLines` | utkast, ikke låst; se [M3-plan](#m3-plan) | avvik mot totalen vises og forklares, ikke skjules | M3 |
| `SettlementPeriods` (avregningsperioder) | `Name`, `StartRoundId`, `EndRoundId` | perioder overlapper ikke | M4 |
| `Settlements` | `PeriodId`, `Revision`, `Status`, `MainMeterKwh`, `SubMeterKwh`, `UnitPrice`, `AllocatedAmount`, `UnallocatedAmount`, `Comment`, `ChangeReason`, `ReplacesSettlementId` | uforanderlig etter godkjenning, bortsett fra status | M4 |
| `SettlementPriceBases` (prisgrunnlag) | faktura, kopi av periode, kWh, forbruksavhengig beløp, pris per kWh, manuell pris med begrunnelse | kopi, ikke bare henvisning | M4 |
| `SettlementLines` (beregningslinjer) | `MeterId`, adresse og seksjonsnummer, start og slutt (`PublicId`, tidspunkt, kWh), `Kwh`, `UnitPrice`, `Amount`, `State`, `Reason` | ingen overlappende intervaller per måler blant gjeldende godkjente | M4 |
| `SettlementCommonItems` (fellesforbruk) | `Kind` (`Difference`, `FixedCost`, `Rounding`, `Common`), `Kwh`, `Amount`, `Rule`, `DecisionReference` | `Rule` tom betyr ikke fordelt | M4 |
| `SettlementEvents` (godkjenning) | `Action`, `PerformedBy` (tekst), `PerformedAt`, `Comment` | bare tillegg | M4 |
| `MeterReplacements` (målerbytter) | `OldMeterId`, `NewMeterId`, `ReplacedAt`, `Reason`, `RegisteredAt`, `EndReadingId`, `StartReadingId`, `AnnulledAt`, `AnnulReason` | bare tillegg; feil annulleres | M2b |
| `MeterExternalIds` | `Source`, `ExternalId` (GUID), `MeterId`, `ValidFrom`, `ValidTo`, `LinkedAt`, `RemovedAt`, `RemovalReason` | unik (kilde, ekstern ID, `ValidFrom`) blant koblinger som ikke er fjernet; perioder overlapper ikke | M2b |
| `FacilitySetups` (anleggsoppsett) | `ValidFrom`, `SubMeterCount`, `ConfirmedAt`, `PhysicallyVerifiedAt`, `Reason` | bare tillegg; antallet utledes aldri av boenheter, ladere eller avlesninger | M2 |
| `ImportBatches` | `Source`, `SchemaVersion`, `ContentHash`, `ImportedAt`, antall nye, hoppet over, konflikter | | M5 |
| `ImportedReadings` | `ExternalId`, `ExternalRevision`, `ExternalRoundId`, `ReadingPublicId`, `ContentHash` | unik (kilde, ekstern ID, revisjon) | M5 |

## 6. Synkroniseringskontrakt

Kontrakten gjelder både filimport (M5) og synkronisering (M7), slik at reglene bare finnes ett sted.

### 6.1 Identiteter

| ID | Hvem lager den | Merknad |
|---|---|---|
| Måler | `Meters.PublicId` i SameieHub er fasit | appens GUID kobles i `MeterExternalIds` for en periode. Ladenummeret kan gi et forslag. Serienummer finnes **ikke** i appens format; det som er ført i SameieHub, vises som kontroll mot den fysiske måleren |
| Avlesningsrunde | appen (`ReadingSession.Id`) | finnes allerede |
| Avlesning | appen (`Reading.Id`) | finnes allerede; følger med i sikkerhetskopi til ny telefon |
| Revisjon | appen, starter på 1 | **finnes ikke i dag**; nytt felt i M7 |
| Enhet | gis ved paring | bare for sporing og tilbakekalling, ikke del av idempotensnøkkelen |

### 6.2 Melding (utkast, versjon 1)

Dette er et **forslag til M7**, ikke dagens filformat. `completedAt`, `revision`, `readAt` og `correctionReason` finnes ikke i appen i dag. Filimporten (M5) bruker dagens format slik det er beskrevet i [integrasjonsdesignet](LADEAVLESNING_INTEGRATION.md#12-filformatet-schemaversion-1).

```json
{
  "contractVersion": 1,
  "round": {
    "roundId": "11111111-1111-1111-1111-111111111111",
    "revision": 1,
    "readingDate": "2027-01-31",
    "completedAt": "2027-01-31T08:31:00+01:00"
  },
  "readings": [
    {
      "readingId": "22222222-2222-2222-2222-222222222222",
      "meterId": "33333333-3333-3333-3333-333333333333",
      "revision": 1,
      "readAt": "2027-01-31T08:15:00+01:00",
      "kwh": "1234.567",
      "lowerValueConfirmed": false,
      "correctionReason": null
    }
  ]
}
```

- Tidspunkt er ISO 8601 med forskyvning og lagres som UTC. `readAt` (avlest), `completedAt`, og tjenestens `receivedAt` holdes atskilt; mottakstid erstatter aldri lesetid.
- kWh sendes som tekst med punktum og tolkes som `decimal`.
- Navn, adresser og fritekstnotater sendes ikke.
- Bare **fullførte** runder sendes.

### 6.3 Idempotens og konflikter

| Mottatt | Resultat |
|---|---|
| ny avlesnings-ID, ingen kollisjon | legges til etter forhåndsvisning |
| samme ID, revisjon og innhold | hoppes over; kvittering som første gang |
| samme ID og revisjon, annet innhold | konflikt |
| høyere revisjon | forslag til korreksjon; gammel verdi går i historikken |
| lavere revisjon enn lagret | hoppes over |
| annen ID, samme måler og tidspunkt | konflikt |
| lavere enn tidligere eller høyere enn senere verdi | konflikt, også når appen har bekreftet |
| ukjent måler | holdes tilbake til den er koblet |
| avlesning brukt i godkjent avregning korrigeres | historikk lagres, avregningen merkes, beløp står |
| slettet i appen | sletter aldri automatisk i SameieHub |

En konflikt overskriver aldri noe. Brukeren velger: behold, korriger med begrunnelse, eller avvis. Valget lagres.

Radene om revisjon gjelder først når appen har revisjonsnummer (M7). Ved filimport avgjør et innholdsavtrykk om samme ID er uendret; se [integrasjonsdesignet](LADEAVLESNING_INTEGRATION.md#45-duplikater-gjentatt-import-og-korreksjon).

### 6.4 Offline-kø (M7)

- Appen lagrer alltid lokalt først. Fullføring legger runden i en utboks i samme lagringsoperasjon.
- Tilstander: `Venter` → `Sendt` → `Mottatt av tjenesten` → `Lagret på PC` → `Importert`, `Avvist` eller `Krever valg`.
- Nye forsøk med økende pause, og en «Send nå»-knapp. En sending kan alltid gjentas uten dubletter.
- Lokale data slettes aldri fordi de er sendt.
- Gjenopprettes SameieHub fra en eldre kopi, leveres rundene på nytt og importeres uten dubletter. Tjenesten må derfor beholde meldinger en avtalt tid.

## 7. API og autoritativ datakilde

### 7.1 Autoritativ datakilde

| Valg | Hva | Vurdering |
|---|---|---|
| **1. PC-ens database er fasit, tjenesten er postkasse** | mobilen leverer, PC-en henter og kvitterer | **Anbefales for piloten.** Liten endring, lite data på internett, dagens backup gjelder. PC-en må være på for å importere. |
| 2. Sentral database er fasit | PC og mobil er klienter | rett for nettløsningen senere, men krever ny database, brukere, ny backup og at Windows-programmet bygges om |

I begge finnes det **én** fasit. Postkassen er aldri fasit: den holder krypterte meldinger i en begrenset tid og en liten målerliste (ID, ladenummer og siste godkjente verdi, uten navn). Ingen uavklart måling slettes uten en dokumentert og godkjent regel; oppbevaringstiden er ikke vedtatt ([integrasjonsdesignet](LADEAVLESNING_INTEGRATION.md#66-oppbevaring-og-sletting-i12)).

```mermaid
flowchart LR
    M[Ladeavlesning på mobil<br/>lokal kø] -->|HTTPS, utgående| T[Mottakstjeneste]
    P[SameieHub på Windows<br/>autoritativ database] -->|HTTPS, utgående: hent og kvitter| T
```

### 7.2 Drift av tjenesten

| | Lokal server (PC-en eller en boks hjemme) | Selvhostet (leid virtuell server) | Administrert hosting |
|---|---|---|---|
| Nåbar uten samme Wi-Fi | bare med innkommende port eller tunnel inn til hjemmenettet | ja | ja |
| TLS og oppdateringer | eget ansvar | eget ansvar | i hovedsak leverandøren |
| Tilgjengelighet | avhenger av strøm, nett og at maskinen står på | god | god |
| Angrepsflate | hjemmenettet eksponeres | serveren må herdes og overvåkes | minst eget arbeid |
| Kostnad | maskinvare | lav fast, mye tid | fast månedlig, lite tid |
| Personvern | data hjemme | databehandleravtale | databehandleravtale, region må velges |

**Anbefaling:** administrert hosting i EU/EØS for en liten mottakstjeneste. Lokal server frarådes, siden den krever en vei inn til hjemmenettet. Leverandør og pris vurderes i M7, og ingen tjeneste opprettes nå.

**Alternativ uten egen tjeneste:** brukeren deler eksportfilen via en egen skymappe eller delingsarket, og SameieHub importerer den (M5). Det virker over internett allerede etter M5, men er manuelt.

### 7.3 Utkast til API (M7)

| Kall | Hvem | Formål |
|---|---|---|
| `POST /api/v1/devices/pair` | mobil, PC | engangskode byttes i enhetstoken |
| `GET /api/v1/meters` | mobil | målerliste publisert av PC-en |
| `PUT /api/v1/rounds/{roundId}` | mobil | idempotent levering |
| `GET /api/v1/rounds/{roundId}` | mobil | status og kvittering |
| `GET /api/v1/inbox?after=...` | PC | hent nye meldinger |
| `POST /api/v1/inbox/{id}/result` | PC | importert, avvist eller konflikt |

Bare HTTPS; eget token per enhet med egen rolle (levere eller hente), kan tilbakekalles, lagres i Android Keystore og Windows' beskyttede lager; bare hash i tjenesten; begrenset størrelse og hyppighet; ingen token eller innhold i logger. Tjenesten er et nytt prosjekt og krever egen godkjenning, og eventuelle nye pakker likeså.

## 8. Sikkerhetsplan

Prioritert etter hva som må være på plass før neste steg. Punktene er **åpne** der ikke annet er merket. Dette er praktiske tiltak, ikke juridisk rådgivning; styret bør kontrollere personvernkravene mot Datatilsynets veiledning.

### P0 – nå

- [ ] Ladeavlesning legges i privat versjonskontroll, uten nøkler. Startdata med ekte navn publiseres aldri.
- [ ] Sikker kopi av appens signeringsnøkkel og passordfiler.
- [ ] Jevnlig JSON-eksport fra telefonen, oppbevart kryptert.
- [x] Utvikling mot SameieHub bruker aldri den ordinære databasen uten uttrykkelig valg (M1, flettet 3. desember 2026).

### P1 – før ekte personopplysninger i SameieHub

| Område | Krav |
|---|---|
| Ansvar og personvern | styret er pekt ut som ansvarlig; formål, behandlingsgrunnlag og informasjon til eierne er skrevet ned; bare nødvendige felt fylles ut |
| Innsyn og sletting | rutine finnes; oppbevaringstid for referatversjoner og godkjente avregninger, som er bygget for ikke å endres, er bestemt |
| Tilgang | egen Windows-konto med passord og skjermlås; stedfortreder avklart |
| Kryptering | BitLocker på PC-en, gjenopprettingsnøkkel et annet sted; alle kopier utenfor PC-en kryptert |
| Backup | ukentlig, etter hver runde og før oppdatering; to steder; antall kopier og sletting bestemt |
| Gjenoppretting | **øvd** på en annen maskin eller konto med kontroll av tallene; framgangsmåte ved uavklart gjenoppretting kjent |
| Logging | logger kontrollert for personopplysninger før de deles |
| Migreringer | oppgraderingstest fra forrige versjon er grønn; hver oppdatering prøves på en kopi først |
| Oppdatering av programmet | bare filer fra `Release build`; SHA-256 kontrolleres; signering vurdert |
| Ren maskin | installasjon, bruk, backup, gjenoppretting, oppdatering og avinstallasjon prøvd på Windows uten .NET, med annen bruker, i Edge og Firefox |
| Parallell drift | regneark eller papir til to avregninger er kontrollert for hånd |
| Repo | ingen ekte navn, målernummer eller fakturaer i repo, tester, skjermbilder eller samtaler med AI-verktøy |
| Faktiske forhold | antall installerte undermålere, målernes desimaler og eventuelle målere uten lader er bekreftet ved anlegget ([E1–E3](LADEAVLESNING_INTEGRATION.md#før-ekte-data-tas-i-bruk)) |

### P2 – før synkronisering over internett

Trusselvurdering; databehandleravtale og region; autentisering og tilbakekalling testet; tapt telefon har en prosedyre; HTTPS uten unntak; hemmeligheter utenfor repo; oppbevaringstid i tjenesten; backup av tjenesten; varsling ved feil; plan for oppdatering av avhengigheter; kontraktsversjon slik at gammel app avvises tydelig.

### P3 – før flere brukere eller flere sameier

Innlogging, roller, autorisasjon, endringslogg, samtidighetskontroll, skille mellom sameier og ekstern sikkerhetsgjennomgang.

### Tilbake til forrige versjon

**Dagens løsning kan ikke garantere dette uten datatap.** Programmet nekter å åpne en database fra en nyere versjon, og det finnes ingen nedgradering. Foreslått regel (B9):

1. Prøv oppgraderingen på en kopi.
2. Ta manuell sikkerhetskopi før oppdatering, i tillegg til `pre-migration`.
3. Kontroller programmet **før** nye data registreres. Da kan forrige versjon installeres og kopien gjenopprettes uten tap.
4. Er nye data registrert, rettes feilen med en ny, høyere versjon. Går man likevel tilbake, må det nye føres inn igjen.

En lesbar eksport av avlesninger, fakturaer og avregninger (M4) reduserer risikoen.

## 9. Migreringsstrategi

- Minst én migrering per milepæl som endrer modellen. Brukte migreringer endres aldri.
- Bare tillegg; ingen kolonner fjernes i versjon 2.0.
- **GUID på eksisterende rader fylles med SQL i migreringen** før den unike indeksen lages, i et format EF Core leser.
- Endrede indekser og sjekkregler kan få SQLite til å bygge tabellen på nytt. Det testes med fremmednøkler på og data i alle tabeller.
- **Fast oppgraderingstest:** database med skjemaet fra `v1.0.0-kodehode` og fiktive data oppgraderes til nyeste, og alle verdier sammenlignes.
- En sikkerhetskopi fra versjon 1 skal kunne gjenopprettes i versjon 2.
- Appens `schemaVersion` og kontraktens `contractVersion` versjoneres uavhengig av databasen.

## 10. Teststrategi

Eksisterende tester og domeneregler beholdes. En test endres bare når regelen den beskytter bevisst endres, og da rapporteres det. `MeetingStatusRules.cs` og testene endres ikke uten rapport og godkjenning. Prinsippene i [TESTING.md](TESTING.md) videreføres, med bare fiktive data.

| Område | Må dekkes |
|---|---|
| Historikk | korreksjon og sletting lager revisjon i samme transaksjon; feil midt i gir ingen endring; uendret tidspunkt beholder sekundene |
| Antall målere | anlegg med 2, 5 og 8 undermålere: komplett, manglende, uregistrert, overskytende, byttet, ny og fjernet måler |
| Beregning | håndregnede eksempler; avrunding; negativ linje; 0 kWh; ladere + ikke fordelt = fakturabeløp |
| Ingen estimering | manglende start, slutt og begge gir ingen beløp; differansen havner aldri på en lader |
| Perioder | dobbel avregning stoppes; avvik vises; målerbytte; sommer- og vintertid |
| Godkjenning | lovlige og ulovlige overganger; godkjent kan ikke endres via tjeneste eller repository |
| Kontrakt | hver rad i [6.3](#63-idempotens-og-konflikter); samme fil to ganger; ukjent versjon; avbrutt import; faste eksempelfiler delt med appen |
| API (M7) | uten, utløpt og tilbakekalt token; feil rolle; for stor melding; gjentatt levering |
| Offline (M7) | ingen nett, brudd midt i sending, omstart av appen |
| Oppgradering og gjenoppretting | fra versjon 1; gammel kopi; nye tabeller med; ny import etter gjenoppretting |
| Arkitektur | `Domain` får ingen nye avhengigheter |

Windows-skriptene og CI beholdes. Manuelle prøver føres i en sjekkliste med dato og resultat.

## 11. Milepæler M0–M7

Hver milepæl krever godkjenning, har egen gren og pull request, består `dotnet build`, `dotnet test` og CI, og avsluttes med kontrollrapport.

```mermaid
flowchart LR
    M0[M0 Plan] --> M1[M1 Trygt grunnlag]
    M1 --> M2[M2 Sporbare målerdata]
    M2 --> M3[M3 Fakturaer]
    M3 --> M4[M4 Avregning]
    M2 --> M5[M5 Mobilimport]
    M4 --> M6[M6 Pilot]
    M5 --> M6
    M6 --> M7[M7 Synkronisering]
```

**Rekkefølge:** M0 → M1 → M2 → M3 → M4 → M5 → M6 → M7. M5 kan tas før M3 hvis dere vil ha mobilimport tidligst. Avregning kommer først fordi importen ellers fyller en database uten den nytten den skal gi.

| Milepæl | Innhold | Akseptansekriterier | Testkrav |
|---|---|---|---|
| **M0 Kartlegging og plan** | dette dokumentet | planen og beslutningene i kapittel 14 er behandlet | lenkekontroll |
| **M1 Trygt grunnlag** | egen utviklingsdatabase, versjonering for 2.0, oppgraderingstest fra versjon 1 | `dotnet run` kan ikke endre `%LOCALAPPDATA%\SameieHub` uten uttrykkelig valg; Windows-versjonen bruker samme sted som før | databasevalg testet; oppgraderingstest grønn |
| **M2 Sporbare målerdata** | korreksjonshistorikk og logisk sletting med begrunnelse, seks desimaler, `PublicId`, serienummer, runder, fysiske målere og målerbytte, tidsavgrensede koblinger, valgfritt antall undermålere; se [krav](#m2--krav) | ingen vei endrer en avlesning uten revisjon; GUID-er overlever backup; et komplett anlegg fra versjon 1 gir samme tall som før; bytte regner aldri på tvers av målere; kravene under | historikk og migrering mot SQLite; anlegg med 2, 5 og 8 undermålere |
| **M3 Fakturaer og prisgrunnlag** | registrere, vise, kontrollere og korrigere fakturaunderlag (tre PR-er: M3a domene og lagring, M3b sider, M3c sammenligning med målt forbruk); se [M3-plan](#m3-plan) | avvik mellom linjesum og total vises alltid og skjules aldri; kreditnota og negative beløp er gyldige; lovlige korreksjoner stoppes ikke av duplikatkontrollen; beløp uendret etter omstart; ingen avlesning endres | domene, lagring og sider |
| **M4 Avregning** | beregning per lader, fellesposter, godkjenning, revisjon, utskrift og eksport | håndregnede eksempler stemmer til øret; manglende avlesning gir ingen beløp; differanse fordeles aldri; godkjent kan ikke endres; dobbel avregning stoppes; reell avregning krever fysisk bekreftet antall undermålere; data i avregning kan ikke fjernes permanent | beregning, overganger, uforanderlighet |
| **M5 Mobilimport** | importere appens JSON-sikkerhetskopi, bruke målerkoblingene fra M2, forhåndsvisning og konflikter; **appen endres ikke** | samme fil to ganger gir ingen nye rader; konflikter overskriver aldri; alt eller ingenting; navn fra filen lagres ikke | hver rad i 6.3, faste fiktive filer |
| **M6 Pilot med ekte data** | gjennomføre P1, pilotrutiner, første runder og avregninger | alle P1-punkter utført eller uttrykkelig akseptert som risiko med dato; gjenoppretting øvd; to avregninger kontrollert for hånd | manuell sjekkliste, ren maskin |
| **M7 Synkronisering** | a) kontrakt og trusselvurdering, b) mottakstjeneste, c) henting i SameieHub, d) utboks og paring i appen | P2 oppfylt; levering uten samme Wi-Fi; ingen innkommende porter på PC-en; gjentatt og forsinket levering gir ingen dubletter; token kan tilbakekalles | API-, offline- og ende-til-ende-tester |

M7 deles i egne godkjenninger for a–d, og ingen tjeneste opprettes før a er godkjent. Endringer i Ladeavlesning skjer i det prosjektet, og krever at det først er under versjonskontroll.

**Pilot:** ønsket fra januar 2027. Mobilappen kan brukes til avlesning som i dag. Ekte personopplysninger bør ikke inn i SameieHub før M1, M2 og P1 er godkjent; avregning i pilot forutsetter M3 og M4. Det er ikke gjort noe tidsestimat. Rekker det ikke, forskyves piloten heller enn at kravene fjernes.

### M2 – krav

Presisert 3. desember 2026. Detaljene står i [integrasjonsdesignet](LADEAVLESNING_INTEGRATION.md). M2a, M2b, M2c og M2d er implementert (se [M2a-status](#m2a-status), [M2b-status](#m2b-status), [M2c-status](#m2c-status) og [M2d-status](#m2d-status)).

**Målere og historikk** (I4 og I8, prinsipielt godkjent):

1. Hver fysisk måler har egen identitet (`PublicId`, serienummer, installert og fjernet).
2. Koblinger til Ladeavlesnings måler-ID-er er tidsavgrensede og overlapper ikke.
3. Målerbytte lagres som historikk, med sluttverdi, startverdi, tidspunkt og begrunnelse.
4. En korreksjon bevarer sekundene (og brøkdeler) når tidspunktet ikke endres.
5. Forbruk regnes aldri på tvers av to fysiske målere.
6. Målerverdier støttes med inntil seks desimaler uten stille avrunding. Høyere presisjon endres eller forkastes aldri uten sporbar håndtering (I3).
7. Avlesninger slettes bare logisk, med obligatorisk begrunnelse og bevart historikk. Data som inngår i avregning, kan ikke fjernes permanent (B8).

**Valgfritt antall undermålere:**

1. Åtte ladere eller undermålere er ikke et generelt krav og hardkodes ikke.
2. Antall boenheter er uavhengig av antall ladere. Flere ladere per boenhet, fellesladere og målere uten lader er utsatt (I17), så det kan foreløpig ikke være flere ladere enn boenheter. Arkitekturen skal kunne utvides.
3. Avstemmingen bruker undermålerne som var i drift i anlegget i den aktuelle perioden.
4. Alle forventede målere må ha gyldig start- og sluttavlesning.
5. En installert, men ikke registrert måler skal oppdages: antall installerte undermålere bekreftes med gyldighetsdato og historikk (I15) og sammenlignes med registrerte målere ([med begrensningen](LADEAVLESNING_INTEGRATION.md#116-en-installert-måler-som-ikke-er-registrert)).
6. Målere opprettes, deaktiveres og skiftes uten tap av historikk.
7. Antall forventede, avleste og manglende målere vises tydelig.
8. Manglende målinger estimeres aldri og regnes aldri som null.
9. Fra versjon 1 overføres åtte automatisk bare når åtte er registrert. Antallet bekreftes fysisk før reell avregning (I16).
10. Antall sikringsskap og undermålere per skap er fleksibelt (I18).

Inndeling (I19), hver med egen godkjenning: **M2a** historikk, logisk sletting, sekunder og presisjon · **M2b** fysiske målere, bytte og koblinger · **M2c** valgfritt antall og ny avstemming · **M2d** runder. Dagens tester for regelen om åtte og for avvisning ved fire desimaler endres da bevisst, og det rapporteres. I3, I9, I15–I19 og B8 ble besluttet 3. desember 2026.

### M3-plan

Status 7. desember 2026: **modellen er godkjent og M3a er implementert (se [M3a-status](#m3a-status)); M3b og M3c er ikke påbegynt.** Eieren godkjente oppdelingen i M3a, M3b og M3c, tok beslutningene D1–D7, og godkjente modelljusteringene og S12–S15 etter gjennomgangen av to fiktive fakturaer (se under). Eksemplene er fiktive og bekrefter ikke hvordan virkelige fakturaer ser ut; det eksemplene ikke viser (strømstøtte, kreditnota, akonto, avrunding, flere perioder) er støttet av modellen, men ikke bekreftet. M3 registrerer bare fakturagrunnlag: ingen fordeling mellom boenheter, ingen pris per kWh, ingen avregning (M4), og ingen avlesning, runde eller avstemming endres. Fakturert strøm og fysisk målt strøm holdes alltid atskilt.

#### Beslutninger (7. desember 2026)

| Nr. | Beslutning |
|---|---|
| D1 | Én faktura per dokument. Strøm og nettleie kan komme hver for seg fra ulike leverandører. Overlappende perioder på ulike fakturaer er normalt og behandles ikke som feil. |
| D2 | Betydningen av «Felles» og differansen (B2) avgjøres senere. M3 tolker ikke differansen. |
| D3 | Alternativ B, fleksibelt. Totalbeløp inkl. mva lagres slik det står. Beløp ekskl. mva, mva-beløp og mva-sats er valgfrie når dokumentet ikke oppgir dem. Manglende mva beregnes eller gjettes aldri. Støtte, kreditter og negative poster er gyldige. |
| D4 | kWh er valgfritt, både på hodet og per linje. |
| D5 | Én hovedperiode per faktura. Egne korreksjonsdokumenter og akonto støttes uten å anta at alt gjelder én enkel avregningsperiode. |
| D6 | «Kontrollert av» er valgfritt fritekstnavn. Kontrolltidspunktet registreres alltid. |
| D7 | Anonymiserte eksempler gjennomgås før modellen låses. Gjort 7. desember med to fiktive fakturaer. |
| S12 | Enhet på linjer: kWh, måned, dag, kW og annet, med fritekst ved «annet». Antall og enhetspris har inntil seks desimaler. |
| S13 | Samlet mva på hodet er nok i M3a; mva-sats er valgfri. Det antas ikke at én sats gjelder alle linjer, og manglende mva beregnes aldri. En faktura med flere satser registreres med samlet mva og tom sats. |
| S14 | `Service` er valgfri: strøm, nettleie, samlet og annet. |
| S15 | Valg av kWh-grunnlag og enhver kostnadsfordeling utsettes til M4. kWh fra separate strøm- og nettleiefakturaer summeres aldri. |
| Presiseringer 7. desember | (1) Linjer er valgfrie; en enkel faktura med bare totalbeløp inkl. mva kan registreres. (2) Oppgis linjer, vises avvik mot total og forklares, uten skjult avrunding. (3) Et dokument uten kjent periode kan lagres som ufullstendig **utkast**, men kan ikke settes til kontrollert før perioden er avklart. (4) Flere mva-satser kan registreres uten at én sats fremstilles som gjeldende for hele fakturaen. (5) Kreditnotaer, negative beløp og korreksjoner støttes. (6) Enkel registrering, avanserte felt som valgfrie utvidelser. (7) Fakturabeløp holdes helt atskilt fra målerstander og avstemming. (8) Ingen kostnadsfordeling og ingen automatisk beregnet strømpris i M3. |
| Justeringer | (1) Ingen absolutt nulltoleranse mellom linjesum og total; avvik vises og håndteres eksplisitt. (2) Fremtidige datoer gir varsel, ikke avvisning. (3) Kreditnotaer og negative beløp er ikke ugyldige. (4) Duplikatkontrollen stopper ikke lovlige kreditnotaer og korreksjoner. (5) En faktura kan ha separate beløp og kWh for strøm, nettleie, støtte og andre linjer. (6) Ingenting kreves som dokumentet ikke oppgir. (7) Fakturert og målt strøm holdes atskilt. |

#### Datamodell for M3a (godkjent 7. desember 2026)

- **`PowerInvoice`** (ett dokument): `PublicId`, `ChargingFacilityId`, `Kind` (dokumenttype: `Invoice`, `CreditNote`, `Prepayment` for akonto, `Other`), `Service` (valgfri: `NotStated`, `Energy`, `Grid`, `Combined`, `Other`; hva dokumentet gjelder, slik at strøm og nettleie kan sees i listen uten å lese linjene), `Supplier`, `DocumentReference`, `InvoiceDate`, `DueDate?`, `PeriodFrom?`, `PeriodTo?` (begge oppgis, eller ingen av dem; ingen bare i et utkast), `TotalInclVat` (påkrevd, kan være negativt), `TotalExVat?`, `VatRate?` (bare når dokumentet oppgir én sats for det hele; tom ved flere satser eller når den ikke står), `VatTotal?` (slik dokumentet oppgir dem, aldri beregnet), `LineAmountBasis` (`NotStated`, `ExVat`, `InclVat`: om linjebeløpene er uten eller med mva), `BilledKwh?`, `CorrectsInvoiceId?` og `CorrectsReferenceText?` (originalen trenger ikke være registrert), `Status` (`Draft` = ufullstendig utkast uten kjent periode, `Registered`, `Checked`, `Invalid`), `CheckedAt?`, `CheckedBy?`, `InvalidReason?`, `DiscrepancyNote?` (forklaring på avvik), `Notes`, `Revision`, `CreatedAt`. Alle beløp er `decimal`; valuta er NOK.
- **`PowerInvoiceLine`** (valgfri, og ingen linjer kreves): `Description` (fritekst slik dokumentet har den), `Kind` (utkast: `Energy`, `GridRent`, `Tax`, `Support`, `PrepaymentDeduction`, `Rounding`, `Other`), `CostType` (`Variable`, `Fixed`, `Unspecified`; settes av brukeren og utledes aldri), `Quantity?` (inntil seks desimaler) og `Unit` (`NotStated`, `Kwh`, `Month`, `Day`, `Kw`, `Other` med påkrevd `UnitText` ved `Other`), `UnitPrice?` (bare hvis dokumentet oppgir den, inntil seks desimaler), `Amount` (påkrevd, fritt fortegn; er med eller uten mva etter `LineAmountBasis` på hodet), `SortOrder`. Linjens kWh er `Quantity` med enhet `Kwh`, og **linjenes kWh summeres aldri**: de overlapper (energiledd og forbruksavgift har begge samme kWh).
- **`PowerInvoiceRevision`**: bare tillegg. Hver endring av en registrert faktura lagrer verdiene slik de var før (hode og linjer), med tidspunkt og påkrevd begrunnelse.
- **Ingen** kopling til avlesninger i modellen. Sammenligningen med målt forbruk (M3c) leses fra eksisterende avstemming og runder og lagrer ingenting.

#### Valideringsregler

| Type | Regel |
|---|---|
| Stopper lagring | leverandør, referanse, fakturadato og totalbeløp mangler (periode kan mangle bare i et utkast) · bare én av periodens to datoer er oppgitt · periodens slutt før start · forfall før fakturadato · mer enn to desimaler på beløp · mer enn seks på kWh og enhetspris · dato før 2000 · beløp og kWh utenfor et rimelig tallområde |
| Stopper ikke (varsel) | fakturadato eller periode frem i tid (akonto og forhåndsfakturering er normalt) · negativt totalbeløp (kreditnota) · negativ kWh · ingen kWh oppgitt · mva-felt som ikke er oppgitt · periode som overlapper andre fakturaer (informasjon, ikke feil) |
| Avvik som må håndteres | linjer er valgfrie; finnes de, sammenlignes summen med totalen på det grunnlaget `LineAmountBasis` oppgir (ekskl. mva mot `TotalExVat`, inkl. mva mot `TotalInclVat`), og bare når begge sider er oppgitt. Samme kontroll gjelder `TotalExVat` + `VatTotal` mot `TotalInclVat`, `VatRate` mot `VatTotal` og antall × enhetspris mot beløp per linje. Avviket vises alltid med beløpet. Registrering krever en forklaring i klartekst (for eksempel «øresavrunding»), eller en linje av typen `Rounding`. En faktura med uforklart avvik kan ikke settes til «kontrollert». Ingen automatisk toleranse |
| Intern mva-konsistens | kontrolleres bare mellom felter som er oppgitt (ekskl. + mva = inkl.), og avvik vises likt. Manglende felt fylles aldri ut |
| Duplikat | samme leverandør (uten hensyn til store/små bokstaver og ekstra mellomrom), samme referanse og samme dokumenttype blant fakturaer som ikke er ugyldige stopper registreringen. En kreditnota eller korreksjon med annen type, eller med egen referanse, stoppes ikke. Lignende dokument (samme leverandør, periode og total, annen referanse) gir bare varsel |
| Utkast og kontroll | et utkast (uten periode) kan lagres og endres, men kan ikke settes til kontrollert. Kontrollert krever kjent periode og at avvik mellom linjer og total er forklart. En faktura med uforklart avvik står som registrert |
| Endring | alltid revisjon med begrunnelse. En endring nullstiller «kontrollert». En ugyldig faktura endres ikke; den vises med historikk. En feil rettes med nytt dokument eller ny faktura, ikke ved sletting |

```mermaid
stateDiagram-v2
    [*] --> Utkast: periode ukjent
    [*] --> Registrert: periode kjent
    Utkast --> Registrert: periode avklart
    Utkast --> Ugyldig: gjort ugyldig med begrunnelse
    Registrert --> Kontrollert: kontrollert (tidspunkt, valgfritt navn)
    Kontrollert --> Registrert: endret med begrunnelse
    Registrert --> Registrert: endret med begrunnelse
    Registrert --> Ugyldig: gjort ugyldig med begrunnelse
    Kontrollert --> Ugyldig: gjort ugyldig med begrunnelse
```

#### Gjennomgang av to fiktive eksempler (7. desember 2026)

Eieren ga to fullstendig fiktive fakturaer: en nettleiefaktura (fire linjer ekskl. mva, 1 200 kWh, 808,00 + 202,00 = 1 010,00 kr) og en strømfaktura (to linjer, 1 200 kWh, 913,00 + 228,25 = 1 141,25 kr), begge for 1.–30. november 2026. Regnestykkene er kontrollert og stemmer. I repoet brukes nøytrale leverandørnavn i tester; tallene kan beholdes. Eksemplene er fullstendig fiktive testeksempler. De gir grunnlag for å begynne M3a, men erstatter ikke validering mot reelle anonymiserte fakturaer, som kreves før pilot og før økonomiske oppgjør. De bekrefter ikke hvordan virkelige fakturaer ser ut.

**Hva eksemplene viste, og endringen i modellen**

| Funn | Konsekvens |
|---|---|
| Kapasitetsleddet er «1 måned × 350,00 kr», altså ikke kWh | Linjens `Kwh` er erstattet av `Quantity` og `Unit`. Uten dette gikk antall og enhet tapt |
| Enhetspris har tre desimaler (0,095) | `UnitPrice` tillater inntil seks desimaler, beløp to |
| Alle linjer er ekskl. mva, mva er bare en samlelinje (25 %, 202,00 kr) | `LineAmountBasis` på hodet, `VatRate` og `VatTotal` på hodet, og én `Amount` per linje i stedet for fire mva-felt per linje. Standard og tapsfritt for begge eksemplene |
| Energiledd (800 + 400 kWh) og forbruksavgift (1 200 kWh) har overlappende kWh | Linjenes kWh summeres aldri. kWh på hodet (1 200) er det dokumentet oppgir samlet |
| Strøm og nett er to dokumenter med ulik leverandør, samme periode og samme kWh | Ingen duplikatvarsel (se under). `Service` gjør dem lette å skille i listen |
| Fast kostnad (kapasitetsledd, fast månedsbeløp) og variabel kostnad (energiledd, strøm, forbruksavgift) i samme dokument | `CostType` per linje, satt av brukeren; `Kind` (energi, nettleie, avgift, annet) er en egen akse |
| Ingen linjer kreves for å registrere en faktura | Linjer er valgfrie. Standardskjemaet har bare hodet |

**Duplikat.** Nøkkelen er (normalisert leverandør, referanse, dokumenttype). `BKK`/`TEST-BKK-2026-011` og `Testkraft`/`TEST-KRAFT-2026-011` har ulik leverandør og referanse, så ingen varsel. «Lignende dokument» (samme leverandør, periode og total) slår heller ikke til. Samme periode og samme kWh på to fakturaer er normalt og gir bare en nøytral opplysning.

**Fakturert og målt kWh.** Hver faktura har sin egen `BilledKwh`. Programmet summerer aldri kWh over fakturaer: 1 200 + 1 200 er ikke 2 400, fordi det er samme fysiske energi, og programmet kan ikke se at to dokumenter gjelder samme energi. Slik skal M3c vise det: hver fakturas kWh for seg, ved siden av hovedmålerens målte kWh, og et varsel når to fakturaer i samme periode oppgir ulik kWh. Samlet kostnad kan summeres av brukerens egne valg av fakturaer, men en kostnad per kWh beregnes ikke i M3 (1,7927 kr/kWh er bare et testeksempel). Valget av kWh-grunnlag når prisen regnes ut er et M4-spørsmål (S15).

**Standardskjema og avansert.** Standard: leverandør, dokumenttype (forvalgt: ordinær faktura), referanse, fakturadato, forfall, periode, totalbeløp inkl. mva, kWh (valgfri) og merknad. Avansert (åpnes ved behov): `Service`, ekskl. mva, mva-sats og mva-beløp, linjene, korreksjonskobling, forklaring på avvik. Kontrollene gjelder uansett om de avanserte feltene er åpnet.

**Hva eksemplene ikke kan avklare** (ingenting er fylt ut med antakelser):

| Tema | Status |
|---|---|
| Strømstøtte | ingen eksempel; linjetypen `Support` med negativt beløp er støttet av modellen, men ikke bekreftet mot en ekte faktura (S1, S4) |
| Kreditnota | ingen eksempel; negativt totalbeløp og kobling til original er støttet, men ikke bekreftet (S1, S10) |
| Akonto og sluttoppgjør | ingen eksempel; hvordan fratrukket akonto vises er ukjent (S10) |
| Avrunding | begge eksemplene har eksakte beløp, så avrundingsregelen (S5) er ikke prøvd |
| Flere perioder og linjeperioder | ingen eksempel; ingen periodefelt per linje i M3a (S8) |
| Flere mva-satser | ingen eksempel (S13) |
| Målepunkt-ID eller anleggsnummer | ikke vist; tas ikke med før et eksempel viser det (S7) |
| Dokumenter uten periode | begge har periode, så S2 er ikke prøvd |
| Samlefaktura strøm og nett | ikke vist, så `Service = Combined` er ikke bekreftet |

#### Hva anonymiserte eksempler må vise

Eksemplene gis som tekst i samtalen og **lagres ikke i repoet** (offentlig). Bytt ut navn, adresser, kundenummer, anleggs- og målepunkt-ID, KID og kontonummer med plassholdere, men behold strukturen og tallene slik de er (tallene kan endres hvis regneforholdene mellom dem bevares, inkl. avrunding og fortegn). Ønsket utvalg: en vanlig strømfaktura, en nettleiefaktura, og om mulig en kreditnota, en akonto- eller sluttoppgjørsfaktura og en faktura med strømstøtte. Hvert eksempel må vise:

1. Alle felt i hodet: leverandør, fakturanummer og andre referanser, fakturadato, forfall, periode og eventuelt flere datoer (for eksempel avlesningsdato).
2. Hver linje med beskrivelse, antall (kWh, dager, kW), enhetspris, beløp og eventuell egen periode.
3. Hvordan mva står: per linje, som samlelinje per sats, eller bare som total. Hvilke satser som forekommer, og om noe er fritatt.
4. Om beløpene på linjene er med eller uten mva.
5. Totalbeløpet og eventuelle delsummer, avrunding (øresavrunding) og hva «å betale» er.
6. Negative linjer (støtte, kreditt, fratrukket akonto), og hvordan de vises (minus, parentes, «kr»).
7. kWh: bare en samlet verdi, flere verdier (energi, nett), eller ingen. Om samme kWh er gjentatt på flere linjer.
8. Fakturaer med flere perioder, delperioder med ulik pris, eller avlesning som ikke følger fakturaperioden.
9. Hvordan korreksjoner og kreditnotaer viser til den opprinnelige fakturaen.
10. Antall desimaler på priser, kWh og beløp.

#### Siste designspørsmål (avklares med eksemplene)

| Nr. | Spørsmål | Foreløpig forslag |
|---|---|---|
| S1 | Dokumenttyper: holder `Invoice`, `CreditNote`, `Prepayment`, `Other`, eller trengs sluttoppgjør og korreksjon som egne typer? | de fire; korreksjon er en av dem med `CorrectsInvoiceId` |
| S2 | Er perioden alltid oppgitt? Hva med et rent gebyr uten periode? | **besluttet:** uten periode kan dokumentet lagres som utkast, men ikke kontrolleres |
| S3 | Hva betyr kWh på hodet når en faktura har både energi og nett? | valgfritt, forklart som «samlet kWh dokumentet oppgir»; per linje er hovedregelen |
| S4 | Oppgir linjene beløp med eller uten mva? | **besluttet:** én `Amount` per linje, og `LineAmountBasis` på hodet (`NotStated`, `ExVat` eller `InclVat`) sier hva beløpene er. Det finnes ikke separate beløp inkl. og ekskl. mva per linje, og ingenting beregnes |
| S5 | Skal avvik under en grense (for eksempel under 1 kr) behandles som tydelig øreavrunding med enklere melding? | ingen automatisk grense; forklaring kreves uansett |
| S6 | Leverandørnavn: fritekst med normalisering, eller et enkelt register senere? | fritekst nå; register senere |
| S7 | Trengs målepunkt-ID eller anleggsnummer fra fakturaen for å koble til riktig hovedmåler? | valgfritt tekstfelt, ikke del av en regel |
| S8 | Har linjer egne perioder, for eksempel nettleie for to måneder med ulik pris? | ikke i M3a; avgjøres av eksemplene |
| S9 | Kan en ugyldig faktura gjenopprettes? | nei; registrer på nytt |
| S10 | Hvordan vises en fratrukket akonto, som linje eller som eget felt? | linjetype `PrepaymentDeduction` |
| S11 | Valuta: bare NOK? | ja |
| S12 | Linjemengde: enum for enhet (kWh, måned, dag, kW, annet), eller fri tekst? | **besluttet:** enum med fritekst ved annet |
| S13 | Flere mva-satser på samme dokument? | **besluttet:** samlet mva på hodet, sats valgfri |
| S14 | Skal `Service` (strøm/nett/samlet) finnes på hodet? | **besluttet:** ja, valgfri (strøm, nettleie, samlet, annet) |
| S15 | Hvem velger kWh-grunnlaget i M4 når to fakturaer gjelder samme energi? | **besluttet:** utsatt til M4; aldri summert |

#### Gjennomføring

1. **Nå:** denne dokumentasjonen (egen dokumentasjons-PR, flettes av eieren). Ingen kode og ingen migrering ennå.
2. **M3a** (egen feature branch og pull request fra oppdatert `main`, etter at dokumentasjons-PR-en er flettet; omfatter domene, linjer, revisjon, regler, tjeneste, repository og migrering, ikke sidene): domene, regler, repository og én ny migrering med bare nye tabeller, TDD, testet mot isolerte kopier med fiktive data. Debug-, Release- og CI-tester. Ingen automatisk fletting.
3. **M3b:** sidene (liste, registrering, detalj med linjer, status og historikk) i det nye designsystemet.
4. **M3c:** sammenligning av fakturaperiode og avlesningsperiode, og av kWh på faktura og målt kWh, side om side. Ufullstendig avstemming vises som ikke beregnet og regnes aldri som godkjent.

Ordinær database, demodatabase, målerhistorikk og Ladeavlesning røres ikke.

### M3a-status

Status 7. desember 2026: **implementert på egen gren og lagt fram som pull request; ikke godkjent eller flettet.** Bare domene, lagring og migrering; ingen sider (M3b) og ingen sammenligning med målt forbruk (M3c).

- **Domene:** `PowerInvoice` (med `PowerInvoiceLine`), `PowerInvoiceRevision`, `PowerInvoiceRules` (ingen lagring) og `PowerInvoiceService`. Modellen er den godkjente fra planen over, med disse presiseringene: fakturaen har `UpdatedAt`, og `SupplierKey` og `ReferenceKey` (teksten uten forskjell på store og små bokstaver og ekstra mellomrom) som databasens unike indeks bruker; `PowerInvoicePlan` har `ReplacesLines`.
- **Avvik** (linjer mot total, mva mot totaler, mengde × pris mot linjebeløp) beregnes av `PowerInvoiceRules.FindDiscrepancies` og lagres ikke. Bare det dokumentet oppgir sammenlignes, og et beløp som er lik det beregnede avrundet til hele øre regnes ikke som avvik. En faktura med uforklart avvik kan registreres, men ikke kontrolleres; forklaringen står i `DiscrepancyNote`.
- **Historikk:** hver endring og hver ugyldiggjøring lagrer fakturaen slik den var (hode og linjer, som tekst i `PowerInvoiceRevisions.SnapshotJson`) med begrunnelse. Linjene er gjeldende tilstand og erstattes ved endring; verdiene de hadde står i revisjonen. Å kontrollere en faktura lager ingen revisjon, siden ingenting går tapt; tidspunkt og navn står på fakturaen, og står i neste revisjon hvis den endres.
- **Samtidige endringer:** `Revision` på fakturaen må stemme med skjermbildet (`ChangedInTheMeantime`), og databasens unike indekser holder hvis to programmer skriver samtidig (samme leverandør, referanse og dokumenttype gir `Duplicate`).
- **Databasen** har restriktive fremmednøkler, en CHECK-regel for perioden (begge datoer eller ingen, og kun mangler i utkast eller ugyldig faktura), og ingen kobling til målere, avlesninger eller runder. Migreringen `AddPowerInvoices` oppretter bare tre nye tabeller.
- **Ikke gjort i M3a:** sider, sammenligning med målt kWh, fordeling og pris per kWh (M4), og validering mot reelle anonymiserte fakturaer.

### M2a-status

Status 4. desember 2026: **godkjent og flettet til `main`** (pull request 8). Den avbrutte migreringslåsen ble rettet etterpå (pull request 9).

| Del | Resultat |
|---|---|
| Stabile ID-er | `PublicId` på målere og avlesninger, også for rader fra versjon 1 |
| Korreksjon | krever begrunnelse; verdiene fra før endringen lagres i samme transaksjon |
| Sletting | logisk, med begrunnelse; avlesningen kan gjenopprettes, og kronologien kontrolleres på nytt |
| Sekunder | beholdes når tidspunktet ikke endres i korreksjonen |
| Presisjon | inntil seks desimaler; flere avvises uten avrunding. Konfliktbehandlingen med lagret originaltekst kommer med importen (M5) |
| Migrering | `AddMeterReadingHistory` legger bare til; ingen tabell bygges om, og ingen eksisterende verdi endres |
| Samtidige endringer | kontrolleres på nytt i lagringstransaksjonen; foreldede skjemaer og dialoger avvises (rettet i kvalitetskontrollen 4. desember) |

Kjent og gjenstående:

- En database som er oppgradert, kan ikke brukes av en eldre programversjon.
- Vernet av historikken ligger i programmet og i fremmednøklene. Noen som skriver SQL rett i databasefilen, kan fortsatt endre den.
- Avlesningslisten og historikken hentes med flere spørringer. Endres noe i en annen fane akkurat imens, kan visningen være ujevn til siden lastes på nytt. Lagrede data påvirkes ikke.
- Drepes programmet mens en migrering kjører, blir EF Cores migreringslås liggende. Det ble ikke rettet i M2a, men i en egen pull request etterpå: se [ARCHITECTURE.md](ARCHITECTURE.md#oppstart-etter-en-avbrutt-migrering).
- Målerbytte kom i M2b. Antall undermålere og avlesningsrunder hører til M2c og M2d.

### M2d-status

Status 7. desember 2026: **ferdig og flettet til `main`** (pull request 12). Modellen følger Ladeavlesning (tilstandene Draft, Completed og Cancelled, avlesningsdato, én avlesning per måler og runde); se [integrasjonsdesignet](LADEAVLESNING_INTEGRATION.md). Ingen JSON-import, ingen synkronisering og ingen endringer i Ladeavlesning.

| Del | Resultat |
|---|---|
| Runde | `ReadingRound`: `PublicId`, tidspunkt (med sekunder), tilstand, merknad, `Revision`, kontrollert, fullført, avbrutt og begrunnelse. Siden `/elbillading/runder` lister dem; `/elbillading/runder/{PublicId}` åpner én |
| Tilstander | `Draft` → `Completed` eller `Cancelled`; ingen andre og ingen vei tilbake. En kontroll er et tidspunkt på utkastet, ikke en egen tilstand |
| Forventede målere | målerne i drift på rundens tidspunkt (fysiske målere, M2b), hovedmåleren først, deretter undermålerne etter skap. Ved et målerbytte på nøyaktig rundens tidspunkt forventes både den gamle og den nye. Når runden avsluttes, lagres listen (`ReadingRoundMeters`), så en senere bytte ikke endrer en gammel runde |
| Avlesninger | vanlige `MeterReading`-rader med egen `Id`, `PublicId` og historikk. Koblingen er en egen tabell (`ReadingRoundReadings`, unik på avlesningen), så ingen eksisterende tabell er endret. Alle avlesninger i runden har rundens tidspunkt |
| Eksisterende avlesninger | verken migreringen eller opprettelse av en runde knytter noe. Avlesninger som allerede finnes på nøyaktig rundens tidspunkt for forventede målere tilbys på rundesiden og knyttes bare når brukeren trykker «Knytt til runden». De får opprinnelsen `LinkedLater`, og vises som «knyttet i etterkant». Verdi, `Id` og `PublicId` endres ikke |
| Fullføring | krever at alle forventede målere er avlest, at ingen avlesning er for en måler som ikke skulle leses, at antallet undermålere stemmer med oppgitt antall på tidspunktet (M2c; ingen erklæring gir ikke stopp, men vises), og at verdiene er markert som kontrollert. Enhver endring av en avlesning i utkastet fjerner kontrollen |
| 0 og manglende | 0 kWh er en avlesning. En tom rute er ikke avlest, vises som «Mangler» og lagres aldri. Ingenting estimeres |
| Avbrutt | bare fra utkast, med begrunnelse. Avlesninger runden selv registrerte (`CreatedByRound`) slettes logisk med en revisjon som har begrunnelsen og tas dermed ut av alle beregninger; ingenting fjernes. Avlesninger som ble knyttet i etterkant (`LinkedLater`) endres ikke: koblingen frigjøres (`ReleasedAt`), og de er vanlige avlesninger igjen som kan knyttes til en ny runde. Et gjentatt avbrudd avvises og endrer ingenting. Tidspunktet kan brukes på nytt |
| Etter fullføring | en avlesning rettes eller slettes med begrunnelse som før (M2a). Runden forblir fullført, `Revision` øker, og runden viser antall endringer etter fullføring, rettet-merking og «slettet etter at runden var avsluttet». Tidspunktet til en avlesning i en runde kan ikke endres |
| Samtidighet | hver endring planlegges inne i databasetransaksjonen fra det som er lagret. Fullfør, kontroller og avbryt sender med nummeret brukeren så (`Revision`) og avvises som «endret i mellomtiden» hvis det er foreldet. Registrering av en måler som allerede er avlest, avvises. Databasen har i tillegg unik indeks for ett utkast om gangen, ett tidspunkt per runde som ikke er avbrutt, og én aktiv runde per avlesning |
| Migrering | `AddReadingRounds`: tre nye tabeller og indekser, ingen eksisterende tabell endres, ingen rad skrives. `AddReadingRoundLinkOrigin`: kolonnene `Origin` og `ReleasedAt` på koblingstabellen |
| Tester | rundereglene (domene), SQLite (migrering, samtidighet, korreksjoner, databasens egne regler) og sidene; 2, 5 og 8 undermålere |

Beslutninger med alternativer står i [ARCHITECTURE.md](ARCHITECTURE.md#m2d-avlesningsrunder).

Kjent og gjenstående:

- **Ny avlesning (eierens beslutning, kontroll før merge av PR 12):** nye ordinære avlesninger skal på sikt gå gjennom avlesningsrunder, men separate historiske og administrative enkeltavlesninger skal fortsatt støttes. Siden «Ny avlesning» (`/elbillading/avlesning`) er ikke omlagt i M2d; den registrerer fortsatt et sett uten runde. Slike avlesninger kan knyttes til en runde på samme tidspunkt, bare på forespørsel. Omleggingen er et senere, avgrenset arbeid: sette avlesningene i en runde som standard, beholde en tydelig vei for enkeltavlesninger, og avklare hva som skjer med dem som allerede finnes. Den skal planlegges og godkjennes for seg.
- Eldre avlesninger (fra før M2d) er ikke samlet i runder automatisk. Det er bevisst: tidspunktene kan avvike litt, og noe skal ikke gjettes.
- «Kontrollert» er en bekreftelse fra bruker, ikke en kontroll programmet kan gjøre. Fysisk kontroll av antall undermålere kreves fortsatt først i M4.
- Importen fra Ladeavlesning (M5) og synkroniseringen (M7) skal bruke de samme rundene, men er ikke laget. `readingDate` uten klokkeslett, utkast fra appen og den historiske startrunden håndteres i M5.
- Korreksjon av en avlesning i en runde skjer fortsatt fra målerens side, ikke fra rundesiden.
- Testen `DatabaseStartTests.ADevelopmentStart_UpgradesOnlyItsOwnDatabaseWhenTheOrdinaryOneIsFromVersion1` feilet én gang på GitHub (SQLite «disk I/O error») uten at koden var endret; ikke avklart om det er en ustabil test.

### M2c-status

Status 6. desember 2026: **ferdig, godkjent og flettet til `main`** (pull request 11). Eieren godkjente tre valg før implementasjonen: skapnummer som heltall uten fast antall skap, overføring fra versjon 1 bare når åtte er registrert, og at en avstemming kan være fullstendig med et oppgitt, men ikke fysisk kontrollert antall (tydelig merket).

| Del | Resultat |
|---|---|
| Antall undermålere | `FacilitySetups`: en erklæring med gyldig fra, antall (0–1000), bekreftet, valgfri fysisk kontroll, begrunnelse og kilde. Bare tillegg; en ny erklæring gjelder fra sitt tidspunkt og de tidligere blir historikk |
| Boenheter, ladere og målere | tre ulike tall på siden «Anlegg» (`/elbillading/anlegg`); antallet regnes aldri ut av dem |
| Sikringsskap | `CabinetNumber` er et heltall fra 1 til 99 på undermåleren; ingen skaptabell og ingen fast fordeling |
| Avstemming | erklært antall holdes mot registrerte plasser i hvert delintervall av perioden; forventet, avlest og manglende vises hver for seg; ingen differanse når noe mangler; en måler som er installert, men ubrukt, teller med |
| Fysisk kontroll | en erklæring uten kontroll gir fullstendig avstemming, men merket «ikke kontrollert ved anlegget». Fysisk kontroll kreves først ved godkjenning (M4) |
| Migrering | `AddFacilitySetups`: ny tabell, `Meters` bygges om én gang for å endre sjekkregelen for skap, og en erklæring på 8 fra 2000-01-01 («overført fra versjon 1», ikke kontrollert) legges inn bare når nøyaktig åtte plasser med undermåler er registrert |
| Tester | regelen om åtte er fjernet; testene som trengte den, erklærer nå åtte (se under) |

Bevisste testendringer: testene som tidligere forutsatte at åtte var fast, erklærer nå åtte i oppsettet i stedet. Skapnummertestene godtar nå 1–99 (nummer 3 var tidligere ugyldig; 0 og 100 avvises). Avstemmingsvisningen har fått egne tellefelt, så noen sider- og tekstkontroller er justert.

Kjent og gjenstående:

- M2b-begrensningen om annullering av koblinger til eksterne målere berører ikke M2c: avstemmingen leser ikke koblinger.
- Tilbakedaterte erklæringer er tillatt (ikke i fremtiden). Et kort avvik på under 24 timer ved en endring tolereres.
- Fysisk kontroll er en påstand fra bruker; programmet kan ikke etterprøve den. **Besluttet av eieren 6. desember 2026:** en avstemming kan være fullstendig uten fysisk kontroll, men det vises som eget merke og egen melding, atskilt fra fysisk verifisering. Økonomisk godkjenning (M4) skal kreve fysisk kontroll av forventet antall undermålere.
- Samtidige erklæringer: SQLite skriver én om gangen, hver får egen `Id`, og gjeldende erklæring er den med seneste «gjelder fra» og, ved lik tid, høyeste `Id` (den som ble lagret sist). Historikken sorteres etter samme regel. Testet med samtidige registreringer.
- En database som er oppgradert, kan ikke brukes av en eldre programversjon.

### M2b-status

Status 6. desember 2026: **ferdig, godkjent og flettet til `main`** (pull request 10). Datamodellen og reglene for manglende verdi, tidspunkt og annullering ble godkjent av eieren før implementasjonen.

| Del | Resultat |
|---|---|
| Fysisk måler | egen rad med `PublicId`, serienummer, `InstalledAt`, `RetiredAt`; ukjent er tomt |
| Målerbytte | ett tidspunkt, slutt- og startverdi (eller avkryssing for ikke avlest), obligatorisk begrunnelse, alt eller ingenting |
| Annullering | med begrunnelse, bare mens den nye måleren ikke har andre avlesninger enn startavlesningen fra byttet; bare byttets egne to avlesninger slettes logisk; alt bevares |
| Forbruk | regnes per fysisk måler og summeres per plass; manglende verdi gir ufullstendig |
| Koblinger | `MeterExternalIds` med periode; deles ved bytte; opprettes ikke fra brukergrensesnittet ennå |
| Migrering | `AddPhysicalMeters` legger til og lager to indekser på nytt; ingen verdi eller ID endres |

Kjent og gjenstående:

- Ingen side oppretter koblinger til Ladeavlesnings ID-er; det kommer med importen (M5).
- Rettelse av serienummer og «Tatt i bruk» har ingen endringshistorikk.
- En måler kan ikke byttes bakover i tid hvis den gamle har avlesninger på eller etter byttetidspunktet.
- En startverdi som er fylt inn etter byttet, hører ikke til byttets egne avlesninger. Den må slettes av brukeren før byttet kan annulleres. Avlesninger på en annullert måler kan ikke gjenopprettes.
- Annullering fjerner også koblinger som er lagt inn på den nye måleren etter byttet (ingen side oppretter koblinger ennå).
- Faller en periodegrense nøyaktig på et bytte, gjelder vanlig 24-timers toleranse ved grensen.
- En database som er oppgradert, kan ikke brukes av en eldre programversjon.

### M1-status

Status 3. desember 2026: **ferdig, godkjent og flettet til `main`** (pull request 5), med sikkerhetskontroll og grønn CI.

| Del | Resultat |
|---|---|
| Utviklingsdatabase | `dotnet run` bruker `%LOCALAPPDATA%\SameieHubDev`. Den ordinære mappen krever både `Database__Path` og `--allow-ordinary-database` |
| Windows og demo | ferdige versjoner bruker samme sted som før; demoen er uendret |
| Testversjoner | publiserte bygginger med versjonstillegg nekter den ordinære databasen |
| Oppgradering fra versjon 1 | fast integrasjonstest mot en database laget av koden i `v1.0.0-kodehode` |
| Versjonering | `2.0.0-alpha.N` forberedt; ingen tag, Release eller publisering; installerens `AppId` er uendret |
| Vern av installasjonen | installasjonsfilen for en testversjon nekter å erstatte versjon 1 og ferdige versjoner (lagt til etter egen forespørsel 3. desember) |
| Lenker og andre stinavn | junctions, symbolske lenker, korte navn og `subst` løses opp før sammenligning; harde lenker, brutte lenker og skjulte datastrømmer nektes |

Gjenstår eller er kjent:

- Installasjonsfiler bygget før vernet kom, har det ikke. Det samme gjelder installasjonsfilen for versjon 1 hvis den kjøres over en nyere versjon, og en zip-pakke som pakkes ut oppå programmappen for hånd.
- Banekontrollen gjøres ved oppstart. Lenker i undermappene ved siden av en egen databasefil kontrolleres ikke.
- Oppgraderingstesten fikk innhold med migreringen i M2a.
- Ladeavlesning er ikke endret. Versjonskontroll, sikring av kildekoden og signeringsnøkkelen (P0) tas som eget, prioritert oppdrag før appen endres.

## 12. Videre vekst

Implementeres ikke i M0–M7.

| Mål | Forslag | Hva må bygges ut |
|---|---|---|
| Brukerroller, flere styremedlemmer | ASP.NET Core Identity i nettlaget | autorisasjon ved tjenestegrensen, versjonsfelt og konflikthåndtering |
| Seksjonseiere | egen, smal visning av egne data | eierskap med historikk, streng tilgangskontroll |
| Sentral database | PostgreSQL bak samme repository-grensesnitt | egne migreringer, flytteverktøy, ny backup, tilpasning av datotid, `decimal` og feiloversettelse |
| Flere sameier | **én database per sameie** | valg av database; `Domain` kan stå |
| Nettbasert SameieHub og PWA | dagens Blazor-sider hostet sentralt | HTTPS, innlogging, drift; Interactive Server virker ikke offline |
| Leverandøradministrasjon | egen applikasjon | oppretter sameier og brukere, uten innsyn i innhold som standard |

Regler allerede nå: forretningsregler i `Domain`, GUID på data som utveksles, ingen SQLite-antakelser i `Domain`, tid lagres som UTC. Ingen omskriving foreslås; det SQLite-spesifikke ligger i `Infrastructure`. Å dele kode mellom `SameieHub.Domain` og `Ladeavlesning.Core` anbefales ikke nå: del kontrakten og eksempelfilene, ikke klassene.

## 13. Risikoer

| Risiko | Konsekvens | Tiltak |
|---|---|---|
| Ladeavlesning uten versjonskontroll | tapt eller ødelagt kildekode | P0 |
| Tapt signeringsnøkkel eller telefon | appen kan ikke oppdateres, eller avlesninger går tapt | P0 |
| Utvikling og ekte data på samme PC | data oppgraderes eller ødelegges | M1 først |
| En installert måler mangler i oppsettet | feil differanse og avregning | erklært antall, varsler og fysisk opptelling (M2) |
| Feil i beregningen | feil beløp mellom naboer | håndregnede tester, manuell kontroll |
| Fakturaene passer ikke modellen | omarbeiding av M3 og M4 | anonymiserte eksempler før M3 |
| «Felles» måler mer enn lading | differansen misforstås | avklare B2, nøytrale betegnelser |
| Upresist lesetidspunkt fra appen | avlesning havner i feil periode | brukeren bekrefter ved avvik; eget felt i appen i M7 |
| Tjeneste på internett | angrep, kostnad, personvernansvar | postkasse uten navn, P2, egen godkjenning |
| Offentlig SameieHub-repo | ekte opplysninger publiseres | bare fiktive data; B11 |
| Versjon 2 installeres over versjon 1 | databasen oppgraderes, begrenset vei tilbake | regelen i kapittel 8 |
| Pushet `v*`-tag | starter utgivelsesbygg og endrer versjonsnumre | tagger bare etter godkjenning |

## 14. Beslutninger som krever godkjenning

Besluttet 2. desember 2026: **B0** (planen og rekkefølgen M1–M7), **B1** (Claude Code implementerer godkjente milepæler og forklarer), **B10** for utvikling (egen utviklingsdatabase som standard; kryptering og sikkerhetsrutiner behandles i pilotklargjøringen) og **B16** for forberedelsen (`2.0.0-alpha.N`, ingen tag eller Release; installerens `AppId` og oppdatering endres ikke uten ny godkjenning). 3. desember 2026 ba eieren om vernet mot at en testversjon installeres over versjon 1; `AppId` er fortsatt uendret. Resten av B-beslutningene er åpne. 3. desember 2026 ble også **B8** besluttet, integrasjonsdesignets I1–I11, I13 og I14 prinsipielt godkjent og **I3, I9 og I15–I19** besluttet med presiseringer. I12 (oppbevaringstid) er ikke vedtatt. Status står i [kapittel 10 der](LADEAVLESNING_INTEGRATION.md#10-beslutninger-som-krever-godkjenning).

| Nr. | Område | Spørsmål | Anbefaling | Trengs før |
|---|---|---|---|---|
| B0 | plan | Godkjennes planen og rekkefølgen? | ja, eventuelt med endringer | all kode |
| B1 | arbeidsform | Hvem skriver koden? | Claude Code implementerer godkjente milepæler og forklarer; du kan reservere deler, for eksempel beregningsreglene | M1 |
| B2 | beregning | Måler «Felles» bare ladeanlegget, eller også annet? | må avklares | M3 |
| B3 | beregning | Hvilke fakturaer og linjer kommer, og er sameiet mva-registrert? | **delvis besluttet 7. desember:** mva er valgfri og aldri beregnet (D3); resten avgjøres av anonymiserte eksempler, se [M3-plan](#m3-plan) | M3 |
| B4 | beregning | Faste ledd, kapasitetsledd og strømstøtte? | vedtas av styret; til da fordeles faste ledd ikke | M4 |
| B5 | beregning | Metode ved avvik mellom periodene? | alternativ A | M4 |
| B6 | beregning | Avrunding til øre per lader, rest som ikke fordelt? | ja | M4 |
| B7 | beregning | Hvem godkjenner en avregning, og kreves styrevedtak? | én kontrollerer og godkjenner, henvisning til vedtak er valgfri | M4 |
| B8 | datalagring | Skal avlesninger kunne slettes? | **besluttet 3. desember:** logisk, med begrunnelse og historikk; data i avregning fjernes aldri permanent | M2 |
| B9 | datalagring | Godtas regelen for tilbakegang, med begrensningen? | ja | M6 |
| B10 | datalagring | Egen utviklingsdatabase som standard? Kryptering i pilot? | ja; BitLocker og krypterte kopier | M1, M6 |
| B11 | datalagring | Skal SameieHub-repoet fortsatt være offentlig, og med hvilken lisens? | vurder privat før piloten | M6 |
| B12 | mobil | Skal Ladeavlesning i privat repo, og navnene ut av startdataene? | ja | M5 |
| B13 | mobil | Skal historisk startrunde importeres, og med hvilken dato? | bare med en dato du kan dokumentere | M5 |
| B14 | synkronisering | PC-en som fasit og tjenesten som postkasse? | ja | M7a |
| B15 | synkronisering | Administrert hosting i EU/EØS, budsjett og databehandler? | ja i prinsippet; leverandør velges i M7a | M7b |
| B16 | versjon | `2.0.0-alpha.N`, og samme `AppId` så versjon 2 oppdaterer versjon 1? | ja; ingen tag uten egen godkjenning | M1 |
