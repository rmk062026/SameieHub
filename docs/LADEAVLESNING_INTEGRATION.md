# Integrasjon mellom SameieHub og Ladeavlesning – teknisk design

**Status 3. desember 2026:** forslag til godkjenning. Ingenting her er implementert. Dokumentet bygger på [V2_PLAN.md](V2_PLAN.md) (særlig M2, M5, M7 og sikkerhetsplanen) og utdyper den. Der det avviker, er det merket og ført opp i [kapittel 10](#10-beslutninger-som-krever-godkjenning).

Kildekoden til Ladeavlesning ble **bare lest**. Ingenting ble bygget, kjørt eller endret der. Databaser, signeringsnøkler, passordfiler og sikkerhetskopier ble ikke åpnet. Startdataene i kildekoden inneholder ekte opplysninger og er ikke gjengitt. Alle eksempler her er oppdiktet.

## Innhold

1. [Eksisterende datastruktur](#1-eksisterende-datastruktur)
2. [Feltmapping](#2-feltmapping)
3. [Fiktive JSON-eksempler](#3-fiktive-json-eksempler)
4. [Validerings- og konfliktregler](#4-validerings--og-konfliktregler)
5. [Importdesign for M5](#5-importdesign-for-m5)
6. [Sikker synkronisering for M7](#6-sikker-synkronisering-for-m7)
7. [Trusselmodell og sikkerhetskrav](#7-trusselmodell-og-sikkerhetskrav)
8. [Testmatrise](#8-testmatrise)
9. [Avhengigheter til M2](#9-avhengigheter-til-m2)
10. [Beslutninger som krever godkjenning](#10-beslutninger-som-krever-godkjenning)

## 1. Eksisterende datastruktur

### 1.1 Klasser og metoder som berøres

| Program | Fil | Klasse / metode | Betydning for integrasjonen |
|---|---|---|---|
| Ladeavlesning | `Core/Domain.cs` | `AppData`, `Meter`, `ReadingSession`, `Reading` | innholdet i sikkerhetskopien |
| | | `Backup.Serialize`, `Backup.Options` | filformatet: camelCase, enum som tekst, `decimal` som JSON-tall |
| | | `Backup.Deserialize`, `Backup.Validate` | reglene en gyldig fil oppfyller |
| | | `ReadingLogic.Start`, `SetDate`, `SaveReading`, `Complete` | hvordan dato, tidspunkt og lavere verdi oppstår |
| | | `ReadingLogic.Previous` | rekkefølgen appen regner «forrige» etter |
| | | `Seed.Create` | startdata: nye GUID-er ved første start, én udatert historisk runde |
| | `Persistence/SqliteReadingStore.cs` | `LoadAsync`, `SaveAsync` | hele datasettet som én JSON-rad med revisjonsnummer |
| | `App/Services/AppState.cs` | `MutateAsync`, `RestoreAsync` | atomisk lagring; import i appen erstatter alt |
| | `App/wwwroot/storage.js` | `meterStorage` | PWA-lagring i IndexedDB |
| | `App/Pages/BackupPage.razor`, `Android/AndroidDeviceServices.cs` | `ExportBackup`, `SaveFileAsync` | filen `ladeavlesning-backup.json`, lagret der brukeren velger |
| SameieHub | `Domain/Meter.cs`, `MeterReading.cs` | `Meter`, `MeterReading.CheckKwh` | målertyper, 3 desimaler, `MinReadAt`, `MaxKwh` |
| | `Domain/MeterHistory.cs` | `EnsureFits`, `Sort` | ingen like tidspunkter, aldri lavere enn tidligere eller høyere enn senere |
| | `Domain/ChargingService.cs` | `RegisterReadingSetAsync`, `CorrectReadingAsync`, `DeleteReadingAsync` | i dag: atomisk sett; korreksjon overskriver; sletting fjerner |
| | `Domain/NorwegianTime.cs` | `TryConvertToUtc`, `DateOf` | norsk tid, sommer- og vintertid |
| | `Infrastructure/Persistence/EfChargingRepositories.cs` | `AddRangeAsync` | én transaksjon for flere avlesninger |
| | `Infrastructure/Persistence/SameieHubDbContext.cs` | indekser for `Meters` og `MeterReadings` | unik (måler, tidspunkt), én undermåler per lader, én hovedmåler |

### 1.2 Filformatet (`schemaVersion` 1)

Dette er **eksisterende format**, slik koden skriver det.

| Objekt | Felt | JSON-type | Merknad fra koden |
|---|---|---|---|
| rot | `schemaVersion` | tall | må være 1 |
| | `exportedAt` | tekst, ISO 8601 med forskyvning | settes ved eksport |
| | `meters`, `readingSessions`, `readings` | lister | |
| | `settings` | objekt | må inneholde `"initialized": "true"` |
| `meters[]` | `id` | GUID | tilfeldig, lages i hver ny installasjon |
| | `number` | tekst | ladenummer; tomt er lov for fellesmåleren; unikt blant ladere; kan redigeres |
| | `displayName` | tekst | påkrevd; kan inneholde personnavn |
| | `isActive`, `sortOrder` | sann/usann, tall | rekkefølgen er 1..N, fellesmåleren er 1 |
| | `meterType` | `"Common"` eller `"Charger"` | nøyaktig én `Common`, og den er aktiv |
| | `notes` | tekst | fritekst |
| `readingSessions[]` | `id` | GUID | runden |
| | `readingDate` | `"åååå-MM-dd"` eller `null` | `null` bare for den historiske startrunden |
| | `createdAt` | ISO 8601 | når runden ble opprettet |
| | `status` | `"Draft"` eller `"Completed"` | høyst ett utkast |
| | `isHistoricalSeed` | sann/usann | høyst én |
| | `note` | tekst | fritekst |
| | `meters` | liste | kopi av de aktive målerne da runden startet |
| `readings[]` | `id` | GUID | avlesningen |
| | `meterId`, `readingSessionId` | GUID | én avlesning per (runde, måler) |
| | `readingValueKwh` | tall | akkumulert, ikke negativ, **ubegrenset antall desimaler** |
| | `readingDate` | dato eller `null` | alltid lik rundens |
| | `createdAt` | ISO 8601 (UTC) | settes når raden først lages |
| | `note` | tekst | fritekst |
| | `lowerValueConfirmed` | sann/usann | avleseren bekreftet en lavere verdi |
| | `optionalPhotoReference` | tekst eller `null` | finnes i klassen; ingen annen kildefil viser til det |

### 1.3 Egenskaper integrasjonen må ta hensyn til

| Funn | Konsekvens |
|---|---|
| `createdAt` på en avlesning settes når verdien **først** lagres (automatisk, kort etter inntasting). Rettes verdien i utkastet, står tidspunktet | det er et godt forslag til lesetidspunkt, men ikke et sikkert |
| `SetDate` endrer datoen på runden og avlesningene, ikke `createdAt` | dato og tidspunkt kan sprike |
| I den historiske startrunden er `createdAt` tidspunktet appen ble startet første gang | verdiløst som lesetidspunkt |
| Det finnes **ikke** fullføringstidspunkt, revisjonsnummer, slettemerke, serienummer eller enhets-ID | filen kan ikke selv si hva som er endret, slettet eller hvilken telefon den kom fra |
| Appen kan ikke legge til eller bytte måler. Målersiden endrer bare navn, nummer, notat, aktiv og rekkefølge | et fysisk målerbytte skjer under **samme GUID** |
| Fullførte runder kan ikke redigeres, men `RestoreAsync` erstatter alle data med en fil | en endret eller gammel fil kan gi samme ID-er med annet innhold, eller færre runder |
| En ny installasjon uten gjenoppretting får nye GUID-er og en ny kopi av startrunden | samme fysiske verdier kan komme med nye ID-er |
| `Deserialize` ignorerer ukjente felt | egne tillegg i filen ville forsvinne ved en runde gjennom appen |

## 2. Feltmapping

**Eksisterende** = feltet finnes i fil og i SameieHub i dag. **M2/M5** = foreslått utvidelse i SameieHub. Appen endres ikke før M7.

| Ladeavlesning | SameieHub | Regel | Finnes |
|---|---|---|---|
| `meters[].id` | `MeterExternalIds.ExternalId` → `Meters.Id` / `PublicId` | kobles én gang av brukeren, med gyldighetsperiode | M2, M5 |
| `meters[].meterType` | `Meter.Kind` (`Main`, `Sub`) | `Common` kan bare kobles til hovedmåleren, `Charger` bare til en undermåler | eksisterende |
| `meters[].number` | `EvCharger.ChargerNumber` | bare **forslag** ved kobling; aldri automatisk kobling | eksisterende |
| *(finnes ikke)* | `Meters.SerialNumber` | føres for hånd i SameieHub og vises som kontroll mot den fysiske måleren | M2 |
| `meters[].displayName`, `notes` | – | vises i forhåndsvisningen; **lagres ikke og logges ikke** | – |
| `meters[].isActive`, `sortOrder` | – | importeres ikke; status for laderen styres i SameieHub | – |
| `readingSessions[].id` | `ImportedReadings.ExternalRoundId` → `ReadingRounds` | én runde i appen blir én runde i SameieHub | M2, M5 |
| `readingSessions[].readingDate` | `ReadingRounds.Date` | norsk kalenderdato; `null` gir egne regler | M2 |
| `readingSessions[].status` | – | bare `Completed` importeres | – |
| `readingSessions[].createdAt` | – | brukes bare til å vise rekkefølgen | – |
| `readingSessions[].note`, `meters` | – | lagres ikke | – |
| `readings[].id` | `ImportedReadings.ExternalId` | idempotensnøkkel sammen med kilden | M5 |
| *(finnes ikke)* | `ImportedReadings.ExternalRevision` | 1 for filformatet; en akseptert korreksjon får neste nummer i SameieHub | M5 |
| `readings[].createdAt` | forslag til `MeterReading.ReadAt` | se [4.2](#42-tidspunkt) | eksisterende felt |
| `readings[].readingDate` | kontroll av `ReadAt` | norsk dato av `ReadAt` skal være denne datoen | eksisterende |
| `readings[].readingValueKwh` | `MeterReading.Kwh` | uendret verdi; se [4.3](#43-målerstand) | eksisterende |
| `readings[].lowerValueConfirmed` | vises ved konflikt | overstyrer aldri kronologiregelen | – |
| `readings[].note` | – | vises i forhåndsvisningen; kopieres ikke til `MeterReading.Notes` | – |
| `readings[].optionalPhotoReference` | – | importeres ikke | – |
| `schemaVersion`, `exportedAt` | `ImportBatches.SchemaVersion`, `ExportedAt` | sporbarhet | M5 |
| *(hele filen)* | `ImportBatches.ContentHash` | SHA-256 av filens byte | M5 |
| – | `MeterReading.RegisteredAt`, `Source = Import` | settes av SameieHub | eksisterende / M2 |

**Identiteter.** Måler-GUID, runde-ID og avlesnings-ID lages av appen. `Meters.PublicId` er fasit i SameieHub. Serienummer finnes bare i SameieHub.

**Tid.** `readingDate` er en dato uten tidssone (telefonens lokale dato). `createdAt` har forskyvning. SameieHub lagrer UTC og viser norsk tid (`Europe/Oslo`). Tidspunktet beholdes med full oppløsning og rundes ikke.

## 3. Fiktive JSON-eksempler

### 3.1 Gyldig fil i eksisterende format

Dette eksemplet er kontrollert mot appens egne `Backup.Deserialize`-regler (se [8](#8-testmatrise)). Det har en historisk startrunde, en fullført runde og et utkast.

```json
{
  "schemaVersion": 1,
  "exportedAt": "2027-02-28T09:00:00+00:00",
  "meters": [
    { "id": "aaaaaaaa-0000-0000-0000-000000000001", "number": "", "displayName": "Testfelles", "isActive": true, "notes": "", "sortOrder": 1, "meterType": "Common" },
    { "id": "aaaaaaaa-0000-0000-0000-000000000002", "number": "T1", "displayName": "Testlader en", "isActive": true, "notes": "", "sortOrder": 2, "meterType": "Charger" }
  ],
  "readingSessions": [
    {
      "id": "bbbbbbbb-0000-0000-0000-000000000001",
      "readingDate": null,
      "createdAt": "2026-12-15T10:00:00+00:00",
      "note": "",
      "status": "Completed",
      "isHistoricalSeed": true,
      "meters": [
        { "id": "aaaaaaaa-0000-0000-0000-000000000001", "number": "", "displayName": "Testfelles", "isActive": true, "notes": "", "sortOrder": 1, "meterType": "Common" },
        { "id": "aaaaaaaa-0000-0000-0000-000000000002", "number": "T1", "displayName": "Testlader en", "isActive": true, "notes": "", "sortOrder": 2, "meterType": "Charger" }
      ]
    },
    {
      "id": "bbbbbbbb-0000-0000-0000-000000000002",
      "readingDate": "2027-01-31",
      "createdAt": "2027-01-31T07:10:00+00:00",
      "note": "",
      "status": "Completed",
      "isHistoricalSeed": false,
      "meters": [
        { "id": "aaaaaaaa-0000-0000-0000-000000000001", "number": "", "displayName": "Testfelles", "isActive": true, "notes": "", "sortOrder": 1, "meterType": "Common" },
        { "id": "aaaaaaaa-0000-0000-0000-000000000002", "number": "T1", "displayName": "Testlader en", "isActive": true, "notes": "", "sortOrder": 2, "meterType": "Charger" }
      ]
    },
    {
      "id": "bbbbbbbb-0000-0000-0000-000000000003",
      "readingDate": "2027-02-28",
      "createdAt": "2027-02-28T08:00:00+00:00",
      "note": "",
      "status": "Draft",
      "isHistoricalSeed": false,
      "meters": [
        { "id": "aaaaaaaa-0000-0000-0000-000000000001", "number": "", "displayName": "Testfelles", "isActive": true, "notes": "", "sortOrder": 1, "meterType": "Common" },
        { "id": "aaaaaaaa-0000-0000-0000-000000000002", "number": "T1", "displayName": "Testlader en", "isActive": true, "notes": "", "sortOrder": 2, "meterType": "Charger" }
      ]
    }
  ],
  "readings": [
    { "id": "cccccccc-0000-0000-0000-000000000001", "meterId": "aaaaaaaa-0000-0000-0000-000000000001", "readingSessionId": "bbbbbbbb-0000-0000-0000-000000000001", "readingValueKwh": 1000.00, "readingDate": null, "createdAt": "2026-12-15T10:00:00+00:00", "note": "", "lowerValueConfirmed": false, "optionalPhotoReference": null },
    { "id": "cccccccc-0000-0000-0000-000000000002", "meterId": "aaaaaaaa-0000-0000-0000-000000000002", "readingSessionId": "bbbbbbbb-0000-0000-0000-000000000001", "readingValueKwh": 100.00, "readingDate": null, "createdAt": "2026-12-15T10:00:00+00:00", "note": "", "lowerValueConfirmed": false, "optionalPhotoReference": null },
    { "id": "cccccccc-0000-0000-0000-000000000003", "meterId": "aaaaaaaa-0000-0000-0000-000000000001", "readingSessionId": "bbbbbbbb-0000-0000-0000-000000000002", "readingValueKwh": 1200.50, "readingDate": "2027-01-31", "createdAt": "2027-01-31T07:15:12.3456789+00:00", "note": "", "lowerValueConfirmed": false, "optionalPhotoReference": null },
    { "id": "cccccccc-0000-0000-0000-000000000004", "meterId": "aaaaaaaa-0000-0000-0000-000000000002", "readingSessionId": "bbbbbbbb-0000-0000-0000-000000000002", "readingValueKwh": 183.456, "readingDate": "2027-01-31", "createdAt": "2027-01-31T07:18:40+00:00", "note": "", "lowerValueConfirmed": false, "optionalPhotoReference": null },
    { "id": "cccccccc-0000-0000-0000-000000000005", "meterId": "aaaaaaaa-0000-0000-0000-000000000001", "readingSessionId": "bbbbbbbb-0000-0000-0000-000000000003", "readingValueKwh": 1350, "readingDate": "2027-02-28", "createdAt": "2027-02-28T08:05:00+00:00", "note": "", "lowerValueConfirmed": false, "optionalPhotoReference": null }
  ],
  "settings": { "initialized": "true" }
}
```

Forventet resultat av importen: runden 31. januar tilbys med tidspunktene kl. 08.15 og 08.18 norsk tid; utkastet hoppes over; startrunden utelates til du eventuelt oppgir en dokumentert dato.

### 3.2 Utdrag som skal stoppes eller kreve valg

| Utdrag (fiktivt) | Utfall |
|---|---|
| `"readingValueKwh": 183.4567` | mer enn tre desimaler: avlesningen blokkeres |
| `"readingValueKwh": 183.4560` | godtas: sluttnuller endrer ikke verdien |
| `"readingValueKwh": 1.8E2` eller `"183.456"` | filen avvises: ikke formatet appen skriver |
| `"schemaVersion": 2` | filen avvises: ukjent versjon |
| `"readingDate": "2027-01-31"`, `"createdAt": "2027-02-02T18:00:00+00:00"` | tidspunktet må oppgis av deg |
| samme `id` som en importert avlesning, annen verdi | konflikt |

### 3.3 Foreslått utvidelse: melding ved synkronisering (M7)

**Dette finnes ikke i dag.** Det viderefører utkastet i V2_PLAN 6.2 og krever endringer i appen (`completedAt`, `revision`).

```json
{
  "contractVersion": 1,
  "sameieId": "dddddddd-0000-0000-0000-000000000001",
  "deviceId": "eeeeeeee-0000-0000-0000-000000000001",
  "round": { "roundId": "bbbbbbbb-0000-0000-0000-000000000002", "revision": 1, "readingDate": "2027-01-31", "completedAt": "2027-01-31T08:31:00+01:00" },
  "readings": [
    { "readingId": "cccccccc-0000-0000-0000-000000000004", "meterId": "aaaaaaaa-0000-0000-0000-000000000002", "revision": 1, "readAt": "2027-01-31T08:18:40+01:00", "kwh": "183.456", "lowerValueConfirmed": false, "correctionReason": null }
  ]
}
```

Meldingen inneholder ingen navn, adresser eller notater. kWh sendes som tekst. Innholdet krypteres og signeres før sending ([6.3](#63-kryptering-signatur-og-nøkler)).

## 4. Validerings- og konfliktregler

Grunnregler: **ingen avrunding, estimering, overskriving eller sletting uten at du har valgt det.** Kan reglene ikke forenes uten datatap, stoppes importen eller krever en uttrykkelig beslutning, som lagres.

### 4.1 Filen

| Kode | Kontroll | Ved brudd |
|---|---|---|
| F1 | høyst 20 MB; UTF-8 (BOM godtas) | hele filen avvises |
| F2 | gyldig JSON uten dupliserte egenskapsnavn; begrenset dybde | avvises |
| F3 | `schemaVersion` er tallet 1 | avvises; høyere versjon får egen melding |
| F4 | påkrevde felt finnes med riktig type; enum som tekst; datoer og tidspunkt med forskyvning | avvises |
| F5 | ID-er er GUID-er, ikke tomme og unike per liste; én avlesning per (runde, måler) | avvises |
| F6 | referanser finnes; avlesningens dato er rundens; fullført runde har alle sine målere | avvises |
| F7 | høyst 1000 målere og 100 000 avlesninger; nøyaktig én aktiv fellesmåler | avvises |
| F8 | ukjente felt | vises som advarsel og ignoreres (I6) |

Tallene leses fra JSON-teksten, ikke via `double`. `decimal` kan avrunde stilltiende ved svært mange sifre, så **den rå teksten** kontrolleres før den tolkes.

### 4.2 Tidspunkt

| Situasjon | Regel |
|---|---|
| norsk dato av `createdAt` = `readingDate` | `createdAt` **foreslås** som lesetidspunkt, merket «fra appens registreringstidspunkt». Du godtar det for runden, eller endrer |
| datoene er ulike | du må oppgi klokkeslett. Datoen er rundens |
| du mener rundens dato er feil | annen dato krever begrunnelse, og den opprinnelige datoen står i importloggen (I1) |
| ett klokkeslett oppgis for hele runden | tillatt; alle får samme tidspunkt |
| klokkeslettet finnes ikke (vår) eller to ganger (høst) | `NorwegianTime.TryConvertToUtc` avviser; ved høst velger du |
| tidspunkt i framtiden eller før 2000 | avlesningen blokkeres |
| historisk startrunde (`readingDate` null) | utelates som standard. Tas bare med når du oppgir dato og klokkeslett du kan dokumentere (B13) |

Tidspunktet du velger lagres sammen med importraden, slik at du ikke spørres igjen. Telefonens klokke kan være feil uten at det kan oppdages; derfor vises tidspunktene alltid.

### 4.3 Målerstand

| Situasjon | Regel |
|---|---|
| mer enn tre desimaler (utover sluttnuller) | blokkert. Valg: utelat, eller før inn en verdi du selv har kontrollert på måleren, med begrunnelse. Originalen lagres i importloggen. **Aldri avrunding** (I3) |
| negativ eller over `MaxKwh` | blokkert |
| lavere enn forrige eller høyere enn neste | konflikt, også når `lowerValueConfirmed` er sann. Kontrolleres mot **alt som finnes og alt i samme import** |
| lik forrige | gyldig (0 kWh) |

Ved konflikt på kronologi: **utelat**, **korriger den eksisterende** avlesningen med begrunnelse (M2), eller **registrer målerbytte** (4.6). Senere avlesninger av samme måler vurderes på nytt etter valget.

### 4.4 Måler som ikke er koblet

- Importen oppretter aldri boenheter, ladere eller målere.
- Du kobler måleren til en eksisterende, oppretter den først i SameieHub, eller markerer den som «importeres ikke». Valget lagres.
- Forslag vises når ladenummeret er likt. Navn brukes ikke til matching.
- Type må passe (`Common` ↔ hovedmåler). To målere i appen kan ikke kobles til samme SameieHub-måler i samme periode.
- En kobling som har importerte avlesninger, redigeres ikke. Den avsluttes, og en ny opprettes.

### 4.5 Duplikater, gjentatt import og korreksjon

Idempotensnøkkel: (kilde `Ladeavlesning`, avlesnings-ID). **Innholdsavtrykket** beregnes av måler-ID, runde-ID, verdi, `readingDate` og `createdAt`. Navn og notater inngår ikke.

| Funnet | Utfall |
|---|---|
| ukjent ID, ingen kollisjon | **ny** |
| kjent ID, samme avtrykk | **allerede importert**: ingenting skjer, heller ikke om du har korrigert verdien i SameieHub siden |
| kjent ID, avtrykk lik en **eldre** godtatt revisjon | **eldre versjon**: hoppes over |
| kjent ID, ukjent avtrykk | **konflikt**: behold, korriger med begrunnelse (ny revisjon), eller avvis. Valget huskes for dette avtrykket |
| kjent ID, avlesningen slettet i SameieHub | vises som «slettet i SameieHub»; gjenskapes bare etter uttrykkelig valg |
| ukjent ID, samme måler og nøyaktig samme tidspunkt | konflikt |
| ukjent ID, samme måler, samme norske dato og samme verdi, uten ekstern kobling | **trolig duplikat** (f.eks. ført for hånd, eller ny installasjon av appen): du velger «koble til den eksisterende» (ingen ny rad) eller «egen avlesning» (I7) |
| ID som var importert før, mangler i en nyere fil | ingenting slettes; vises til orientering |

Gjelder korreksjonen en avlesning som inngår i en **godkjent avregning**, lagres historikken, avregningen merkes «underlaget er endret», og beløpene står (V2_PLAN 4.5).

### 4.6 Ufullstendig runde og målerbytte

- **Utkast** importeres aldri. De listes opp.
- En fullført runde dekker bare målerne som var aktive i appen. Målere i SameieHub som mangler, vises som **ikke avlest**, aldri 0. Utelater du en avlesning, merkes runden som delvis importert.
- **Målerbytte:** appen beholder samme GUID. I SameieHub (M2) avsluttes den gamle måleren med sluttverdi, og den nye opprettes med startverdi. Koblingen deles på byttetidspunktet: avlesninger før går til den gamle, fra og med til den nye. Verdiene fra før og etter sammenlignes aldri. Appens notat kan si at bytte har skjedd, men tolkes ikke automatisk.

Det krever at `MeterExternalIds` har **gyldighetsperiode** (`ValidFrom`, `ValidTo`) og er unik på (kilde, ekstern ID, `ValidFrom`) uten overlapp. V2_PLAN 5.2 foreslår unik (kilde, ekstern ID), som ikke kan uttrykke et bytte (I4).

## 5. Importdesign for M5

### 5.1 Flyt

```mermaid
flowchart TD
    A[Velg fil] --> B[Les og valider F1–F8]
    B -- ugyldig --> X[Melding. Ingenting endret]
    B --> C[Koble ukjente målere]
    C --> D[Lag plan: klassifiser hver avlesning]
    D --> E[Forhåndsvisning]
    E --> F{Alle uavklarte har et valg?}
    F -- nei --> E
    F -- ja --> G[Bekreft]
    G --> H[Én transaksjon: kontroller planen på nytt og lagre]
    H -- avvik eller feil --> X
    H --> I[Importlogg og oppsummering]
```

### 5.2 Ansvar og lagdeling

| Del | Lag | Ansvar |
|---|---|---|
| leser for `schemaVersion` 1 | `Infrastructure` | fil til nøytrale verdier; F1–F8. Ingen avhengighet til Ladeavlesnings klasser |
| importplan og regler | `Domain` | klassifisering etter 4.2–4.6, ren logikk, testbar med faste data; bruker `MeterHistory` |
| lagring | `Infrastructure` | **ett** repository-kall som lagrer hele planen i én transaksjon |
| sider | `Web` | filvalg, kobling, forhåndsvisning, valg |

Kontrakten og eksempelfilene deles mellom programmene, ikke klassene (V2_PLAN 12). Et nytt repository-grensesnitt trenger godkjenning.

### 5.3 Forhåndsvisning

- Skriver **ingenting** til databasen.
- Viser filens eksporttidspunkt, antall runder og avlesninger, og antall per utfall: ny, allerede importert, trolig duplikat, konflikt, mangler tidspunkt, ukoblet måler, ugyldig verdi, utkast, historisk startrunde.
- Per runde: dato, tidspunkt som foreslås, verdi, forrige og neste verdi i SameieHub, forbruk, og appens navn og notat (bare vist).
- Eldre eksport enn forrige import gir en advarsel.
- Hver uavklart rad må få et valg («utelat» er et valg). Ingenting velges automatisk for konflikter.

### 5.4 Atomisk lagring

- Én SQLite-transaksjon for importbatch, målerkoblinger, runder, avlesninger, revisjoner og importrader.
- **Inne i transaksjonen** kontrolleres forutsetningene på nytt (kronologi, kjente ID-er, koblinger). Er noe endret siden forhåndsvisningen, avbrytes alt med melding om å lage ny forhåndsvisning.
- Unike indekser er siste skanse: (måler, tidspunkt) og (kilde, ekstern ID, revisjon).
- Ved feil, strømbrudd eller avbrudd er databasen uendret.
- Store importer: maksimumsgrensene gir håndterbar størrelse; ingen delvis lagring i puljer.

### 5.5 Importlogg og sporbarhet

| Tabell | Innhold |
|---|---|
| `ImportBatches` | kilde, `schemaVersion`, SHA-256, `exportedAt`, importtidspunkt, antall per utfall |
| `ImportedReadings` | ekstern ID og revisjon, runde-ID, avtrykk, opprinnelig verdi (tekst) og `createdAt`, valgt tidspunkt, `ReadingPublicId` (tom ved utelatt), utfall, begrunnelse, batch |
| `MeterExternalIds` | kobling med periode og når den ble gjort |

Loggfilen får bare antall og feilkoder. **Ingen navn, notater, filbaner eller målerverdier.** Selve importfilen lagres ikke av SameieHub.

### 5.6 Feilmeldinger

Hver melding sier hva som skjedde, at ingenting er endret, og hva du kan gjøre. Eksempler:

| Kode | Melding |
|---|---|
| F3 | «Filen har et format SameieHub ikke kjenner (versjon 2). Ingenting er importert. Oppdater SameieHub.» |
| F6 | «Filen er ufullstendig: en fullført runde mangler verdier. Ingenting er importert. Lag en ny sikkerhetskopi i appen.» |
| desimaler | «Målerstanden 183,4567 har fire desimaler. SameieHub lagrer tre og runder aldri. Utelat den, eller skriv inn verdien du har kontrollert.» |
| lavere | «Verdien er lavere enn avlesningen 31.12. Den kan ikke lagres uten at du retter den gamle, registrerer målerbytte eller utelater den.» |
| endret grunnlag | «Dataene er endret siden forhåndsvisningen. Ingenting er importert. Lag en ny forhåndsvisning.» |

### 5.7 Historiske importfiler

- Hele filen leses hver gang; allerede importert hoppes over. Samme fil to ganger gir ingen nye rader.
- Eldre filer kan importeres og kan fylle hull. Kronologien kontrolleres på vanlig måte.
- Filene er ukrypterte og inneholder navn. SameieHub tar ingen kopi. Brukeren bør slette eller kryptere dem etter import (P1).
- Etter gjenoppretting av en eldre SameieHub-database importeres siste fil på nytt. Koblinger og valg fra perioden etter kopien må gjøres på nytt.

## 6. Sikker synkronisering for M7

Ingen leverandør velges, og ingen tjeneste opprettes nå.

### 6.1 Målarkitektur

```mermaid
flowchart LR
    subgraph Telefon
        A[Ladeavlesning<br/>lokal database + utboks]
    end
    subgraph Internett
        R[Mottakstjeneste<br/>postkasse: krypterte meldinger,<br/>enheter, status]
    end
    subgraph PC["Windows-PC"]
        S[SameieHub<br/>autoritativ database + innboks]
    end
    A -- "HTTPS ut: lever, spør om status" --> R
    S -- "HTTPS ut: hent, kvitter, administrer enheter" --> R
```

- **PC-en er fasit** (B14). Tjenesten er mellomlager.
- Begge sider bare **kobler ut**. Ingen innkommende port på PC-en eller i hjemmenettet; SameieHub lytter fortsatt bare på `127.0.0.1`.
- Telefonen virker uten nett. SameieHub henter når den kjører, ved oppstart, med jevne mellomrom og med en knapp.

### 6.2 Paring, autentisering og autorisasjon

1. SameieHub har en egen administratorhemmelighet for **sitt** sameie hos tjenesten.
2. SameieHub ber om en engangskode (kort levetid, én gangs bruk, begrenset antall forsøk) og viser den sammen med sameie-ID og PC-ens offentlige nøkler (QR eller tilsvarende).
3. Telefonen lager et eget nøkkelpar i **Android Keystore**, løser inn koden og får et enhetstoken.
4. Eieren bekrefter enheten i SameieHub ved å sammenligne et kort fingeravtrykk på begge skjermene.

| Prinsipal | Får | Får ikke |
|---|---|---|
| telefon | levere runder og se status for **egne** leveranser; hente målerlisten | lese andres leveranser, hente innboksen, administrere |
| PC | hente og kvittere for sitt sameie, publisere målerliste, trekke tilbake enheter | noe i andre sameier |

- Tokener er tilfeldige (minst 256 bit), lagres bare som hash i tjenesten, utløper og fornyes, og kan trekkes tilbake øyeblikkelig. På telefonen i Keystore-beskyttet lager, på PC-en beskyttet av Windows for brukeren. Aldri i database-eksport, logg, URL eller repo.
- **Tilgang til målere** håndheves på PC-en etter dekryptering: bare målere som er koblet, og bare fra enheter som er godkjent. Tjenesten kan ikke se innholdet og kan derfor ikke håndheve dette.
- **Tap av telefon:** trekk tilbake enheten i SameieHub. Tjenesten avviser den, og SameieHub forkaster uimporterte meldinger fra den etter tapstidspunktet til du har vurdert dem.

### 6.3 Kryptering, signatur og nøkler

- TLS for all trafikk, ingen unntak for sertifikatfeil.
- **I tillegg ende-til-ende:** innholdet krypteres til PC-ens offentlige nøkkel og signeres med enhetens nøkkel. Signaturen dekker sameie, enhet, runde, revisjon og innhold. Et innbrudd i tjenesten kan da verken lese eller endre målinger, bare stoppe eller slette dem.
- Bruk en etablert konstruksjon og plattformens kryptografi. Ingen egenkomponert algoritme. Et eventuelt bibliotek krever godkjenning (I9).
- **Rotasjon:** nøkkel-ID i hver melding. PC-en kan lage ny nøkkel og beholde den gamle til køen er tom. Enhetsnøkkel byttes ved ny paring. Mistanke om kompromittering: trekk tilbake alt og par på nytt.
- PC-ens private nøkkel ligger **ikke** i databasen eller sikkerhetskopien. Ny PC krever ny paring; telefonene beholder alt og kan sende på nytt.

### 6.4 Levering og kvittering

```mermaid
sequenceDiagram
    participant A as Telefon
    participant R as Tjeneste
    participant S as SameieHub
    A->>A: fullfør runde og legg i utboks (samme lagring)
    A->>R: PUT runde (kan gjentas)
    R->>R: lagre varig
    R-->>A: mottatt av tjenesten
    S->>R: hent nye
    S->>S: kontroller signatur, lagre i innboks (commit)
    S->>R: kvitter «lagret på PC»
    S->>S: forhåndsvis, importer (commit)
    S->>R: kvitter «importert» eller «avvist/krever valg»
    A->>R: hent status
```

| Status på telefonen | Betyr |
|---|---|
| Venter | ikke sendt |
| Mottatt av tjenesten | varig lagret der, **ikke** på PC-en |
| Lagret på PC | commit i SameieHubs innboks er bekreftet |
| Importert / Avvist / Krever valg | resultat av behandlingen |

- En kvittering gis **bare etter bekreftet varig lagring** i det leddet den gjelder.
- Alle kall kan gjentas. Nøkkelen er (sameie, runde, revisjon); samme innhold gir samme svar, annet innhold avvises som konflikt. Importreglene i kapittel 4 gjelder uendret.
- Forsøk gjentas med økende pause. Mister PC-en kvitteringen, henter den meldingen igjen uten duplikater.
- Telefonen sletter aldri lokale data fordi de er sendt.
- Synkroniserte runder går gjennom **samme forhåndsvisning** som filimport; ingenting importeres uten bekreftelse (I11).

### 6.5 Drift, logging, sikkerhetskopi og gjenoppretting

| Tema | Krav |
|---|---|
| data i tjenesten | krypterte meldinger, enheter (hash av token, offentlig nøkkel), status. Ingen navn eller adresser |
| oppbevaring | meldinger beholdes en avtalt tid også etter import, forslag 90 dager (I12), deretter slettes |
| logging | tidspunkt, enhets-ID, hendelse, statuskode. Aldri token, innhold eller målerverdier. Varsling ved gjentatte avviste kall |
| begrensninger | størrelse per melding, antall per enhet og tidsrom, sperre ved feil paringskode |
| sikkerhetskopi av tjenesten | daglig, kryptert; gjenoppretting prøvd |
| tjenesten gjenopprettes fra eldre kopi | tilbakekallinger kan gå tapt: SameieHub publiserer tilbakekallingslisten på nytt og kontrollerer uansett selv. Telefonene sender ukvitterte runder igjen |
| SameieHub gjenopprettes fra eldre kopi | meldinger innenfor oppbevaringstiden hentes på nytt; eldre sendes på nytt fra telefonen («send historikk») |
| kontraktsversjon | ukjent versjon avvises tydelig; tjenesten oppgir eldste støttede |

### 6.6 Endringer appen trenger (egen godkjenning, etter versjonskontroll)

Nettverkstillatelse; `completedAt` og revisjon; utboks lagret **i samme transaksjon** som fullføringen (egen tabell, så dagens filformat ikke endres); paring og nøkler; statusvisning; korreksjon av fullført runde som ny revisjon med begrunnelse. **PWA-utgaven foreslås holdt utenfor synkronisering** (I10), fordi nettleseren ikke gir tilsvarende beskyttelse av nøkler og data.

## 7. Trusselmodell og sikkerhetskrav

Praktisk gjennomgang med OWASP MASVS (app) og OWASP API Security Top 10, 2023 (tjeneste) som sjekklister. Det er ikke en sertifisering eller ekstern test.

### 7.1 Verdier, aktører og grenser

Verdier: målerhistorikk (grunnlag for penger mellom naboer), personnavn i appen, signeringsnøkkelen, tokener og private nøkler, tilgjengeligheten av dataene.
Aktører: tilfeldig finner eller tyv, nabo med interesse i tallene, angriper på internett, skadelig program på PC eller telefon, uhell.
Tillitsgrenser: telefon ↔ fil ↔ PC; telefon ↔ tjeneste ↔ PC; kildekode ↔ GitHub.

### 7.2 Trusler og tiltak

| Nr | Område | Trussel | Nå | Tiltak / krav | MASVS / API | Når |
|---|---|---|---|---|---|---|
| T1 | Android-app | ulåst eller stjålet telefon gir innsyn | ingen egen applås; dataene beskyttes av Androids skjermlås og filkryptering | krav om skjermlås; vurder applås; tilbakekalling | AUTH, STORAGE | P0, M7 |
| T2 | Android-app | tap av telefon, avinstallering eller «slett appdata» | automatisk sikkerhetskopi er av; eneste kopi er manuell eksport | rutine for eksport etter hver runde; synkronisering reduserer tapet | STORAGE | P0, M7 |
| T3 | Android-app | tapt signeringsnøkkel | nøkkel og passord ligger sammen i en lokal prosjektmappe | to krypterte kopier utenfor PC-en, passordet atskilt | CODE, CRYPTO | P0 |
| T4 | Android-app | falsk eller manipulert APK | sideinstallert, selvsignert | installer bare egen bygging; kontroller signaturen ved oppdatering | CODE, RESILIENCE | P1 |
| T5 | PWA | nettleseren rydder IndexedDB; andre med samme profil leser | ukryptert i nettleseren | ikke for ekte data uten egen vurdering; HTTPS og fast opprinnelse ved eventuell hosting | STORAGE, PLATFORM | P1 |
| T6 | lokale databaser | kopiering av app- eller PC-database | begge ukryptert | skjermlås, BitLocker, egen Windows-konto | STORAGE | P1 |
| T7 | JSON-eksport | filen havner i skymappe, e-post eller feil person | klartekst med navn og notater | oppbevar kryptert, slett etter import; vurder kryptert eksport i M7 | STORAGE, PRIVACY | P1 |
| T8 | JSON-eksport | endrede tall før import | ingen signatur | forhåndsvisning, kronologi, konflikt ved endret innhold, logg med avtrykk; signatur i M7. **Et troverdig endret tall i en ny avlesning kan ikke oppdages i en fil** | CODE | M5, M7 |
| T9 | JSON-eksport | ondsinnet eller svært stor fil | – | F1–F8, ingen kode eller baner tolkes fra filen; ved CSV-eksport nøytraliseres formler | CODE, API10 | M5 |
| T10 | deling av tekst | tekstmelding med navn og tall deles feil | appens delingsark | brukerrutine; vurder uten navn | PRIVACY | P1 |
| T11 | SameieHub | annen bruker eller prosess på PC-en | 127.0.0.1 med engangskode; den som har Windows-kontoen, har dataene | egen konto, oppdatert Windows | AUTH | P1 |
| T12 | SameieHub | feil import ødelegger historikk | – | atomisk import, revisjoner, sikkerhetskopi før første import i en økt | – | M2, M5 |
| T13 | tjeneste | tilgang til andres leveranser ved å gjette ID | – | hver forespørsel autoriseres mot sameie og enhet; objekt-ID alene gir ingenting | API1 | M7 |
| T14 | tjeneste | stjålet eller gjettet token, svak paring | – | lange tilfeldige tokener, utløp, tilbakekalling, engangskode med forsøksgrense, signatur i tillegg | API2, AUTH | M7 |
| T15 | tjeneste | klient setter felt den ikke eier (status, sameie, enhet) | – | server bestemmer identitet og status; ukjente felt avvises | API3, API5 | M7 |
| T16 | tjeneste | overbelastning og kostnad | – | grenser for størrelse og hyppighet, kvoter, budsjettvarsel | API4, API6 | M7 |
| T17 | tjeneste | tjenesten henter adresser oppgitt av klient | – | ingen slik funksjon bygges | API7 | M7 |
| T18 | tjeneste | feilkonfigurasjon, gamle versjoner, glemte endepunkter | – | HTTPS bare, minste rettigheter, oppdatering, liste over versjoner og endepunkter | API8, API9 | M7 |
| T19 | tjeneste | innbrudd gir innsyn eller falske målinger | – | ende-til-ende-kryptering og signatur; PC-en stoler ikke på tjenesten | CRYPTO, NETWORK, API10 | M7 |
| T20 | tjeneste | meldinger slettes eller holdes tilbake | – | telefonen beholder alt; status «lagret på PC» mangler og vises | – | M7 |
| T21 | tap eller tyveri | funnet telefon sender falske runder | – | tilbakekalling; forhåndsvisning og bekreftelse på PC-en | AUTH | M7 |
| T22 | manipulering av avleser | godkjent bruker fører feil tall | – | historikk, kronologi, avstemming mot hovedmåler, eventuelt bilde senere | – | M4, M5 |
| T23 | kildekode | ekte navn og tall publiseres | ligger i kildekode, tester og dokumenter lokalt | se 7.3 | PRIVACY, CODE | P0 |

### 7.3 Privat versjonskontroll for Ladeavlesning (plan, ikke utført)

Prosjektet er ikke under versjonskontroll. `.gitignore` utelater allerede byggemapper, `.local/`, `artifacts/`, `*.keystore`, `*.pfx` og `*.pem`.

**Ekte personopplysninger finnes i kildefilene**, ikke bare i data: startdataene (`Seed.Create`), en test som kontrollerer dem, en annen testfil for nettleseren, en tekst i grensesnittet og to dokumenter. Havner de i den første commiten, ligger de i historikken for alltid, også i et privat repo.

| Steg | Hva |
|---|---|
| 1 | Ta en kryptert kopi av hele prosjektmappen slik den er, utenfor PC-en |
| 2 | Sikre signeringsnøkkel og passord: to krypterte kopier, passordet atskilt fra nøkkelen. Senere flyttes de ut av prosjektmappen (byggeskriptet må da peke dit) |
| 3 | Utvid `.gitignore`: `*.jks`, `*.p12`, passordfiler, `*.db*`, eksporterte `*.json`- og `*.csv`-sikkerhetskopier, `*.apk`, `*.aab` |
| 4 | Bytt ekte startdata, tester, grensesnittekst og dokumenter til oppdiktede **før** første commit. Startdataene brukes bare i en tom installasjon, så telefonen i bruk påvirkes ikke. Appen kan ikke legge til målere, så en ny installasjon får de ekte målerne bare gjennom gjenoppretting av en sikkerhetskopi |
| 5 | Gå gjennom `git status` fil for fil og søk etter navn før første commit |
| 6 | Opprett **privat** repo med totrinnsbekreftelse. Ingen nøkler i GitHub; signering skjer lokalt |

Ingenting av dette gjøres nå. Det krever egen godkjenning (B12).

### 7.4 Sikkerhetskrav i kortform

- **P0 (nå):** steg 1–2 over, jevnlig kryptert eksport, skjermlås på telefonen.
- **P1 (før ekte data i SameieHub):** BitLocker, rutine for eksportfiler, sikkerhetskopi og øvd gjenoppretting (V2_PLAN 8).
- **M5:** F1–F8, atomisk import, ingen navn eller verdier i logger.
- **P2 (før synkronisering):** T13–T21, databehandleravtale og region, prosedyre for tapt telefon.

## 8. Testmatrise

Bare oppdiktede data. Faste eksempelfiler ligger i testprosjektet og deles senere med appen. Nivå: D = domene, I = integrasjon mot SQLite, W = side, A = app, E = ende-til-ende.

| Nr | Scenario | Forventet | Nivå | Når |
|---|---|---|---|---|
| K1 | eksemplet i 3.1 lest av appens regler | godtas | A | utført 3.12.2026, se under |
| K2 | F1–F7 brutt, én fil per regel | avvist, databasen uendret | I | M5 |
| K3 | ukjent felt, BOM, dupliserte egenskapsnavn | advarsel / godtatt / avvist | I | M5 |
| V1 | tre desimaler, sluttnuller, fire desimaler, svært mange sifre, eksponent | godtatt, godtatt, blokkert, blokkert, avvist | D, I | M5 |
| V2 | lavere enn forrige, høyere enn neste, lik; begge i samme import | konflikt, konflikt, godtatt | D | M5 |
| V3 | `createdAt` samme og annen norsk dato, rundt midnatt | foreslått / må oppgis | D | M5 |
| V4 | vår- og høstovergang; framtid; før 2000 | avvist / valg / blokkert | D | M5 |
| V5 | historisk startrunde med og uten oppgitt dato | utelatt / importert med begrunnelse | D | M5 |
| M1 | ukoblet måler; feil type; lik ladenummer | holdes tilbake / avvist / bare forslag | D, W | M5 |
| M2 | målerbytte: avlesninger før og etter delt på to målere | ingen sammenligning på tvers; avstemming riktig | D, I | M2, M5 |
| D1 | samme fil to ganger; eldre fil etter nyere | ingen nye rader | I | M5 |
| D2 | endret verdi under samme ID; deretter den gamle fila | konflikt; eldre hoppes over | D, I | M5 |
| D3 | korrigert eller slettet i SameieHub, så ny import | aldri tilbakeført eller gjenskapt uten valg | I | M2, M5 |
| D4 | ført for hånd først; ny app-installasjon med nye ID-er | trolig duplikat | D | M5 |
| R1 | utkast; runde uten alle SameieHub-målere; utelatt rad | hoppet over / ikke avlest / delvis | D, W | M5 |
| A1 | feil midt i transaksjonen; avbrudd; endring mellom forhåndsvisning og bekreftelse | ingenting lagret | I | M5 |
| A2 | forhåndsvisning alene | ingen skriving | I | M5 |
| L1 | logger etter import og feil | ingen navn, notater, baner eller verdier | I | M5 |
| H1 | korreksjon i SameieHub av en importert avlesning uten å endre tid | sekundene beholdes; revisjon lagres | I, W | M2 |
| H2 | oppgradering fra versjon 1 med nye tabeller; gammel sikkerhetskopi | alt bevart | I | M2, M5 |
| H3 | avlesning i godkjent avregning korrigeres | merket, beløp uendret | D | M4 |
| S1 | uten, utløpt og tilbakekalt token; feil rolle; annet sameie | avvist | I | M7 |
| S2 | gjentatt levering, tapt kvittering, brudd midt i sending, omstart | ingen tap eller duplikat | E | M7 |
| S3 | endret melding i tjenesten; feil signatur; ukjent nøkkel-ID | avvist på PC-en | I | M7 |
| S4 | kvittering før commit (feilinjeksjon) | aldri «lagret» uten commit | I, E | M7 |
| S5 | gjenoppretting av PC og av tjeneste | leveranser kommer igjen uten duplikater | E | M7 |
| S6 | paringskode brukt to ganger, utløpt, gjettet | avvist, sperret | I | M7 |
| S7 | tapt telefon | tilbakekalt, ingen nye leveranser godtas | E | M7 |

**K1:** eksemplet ble kjørt 3. desember 2026 gjennom en midlertidig kopi av `Backup`, `ReadingLogic` og dataklassene, utenfor begge prosjektene og uten startdataene. Resultatet var godkjent, med 2 målere, 3 runder og 5 avlesninger. Det er ikke en fast test ennå.

## 9. Avhengigheter til M2

M5 kan ikke bygges før disse er på plass:

| M2 må levere | Hvorfor M5 trenger det |
|---|---|
| `PublicId` på målere og avlesninger | stabile ID-er for kobling og importlogg, også etter gjenoppretting |
| `ReadingRounds` | runden fra appen må kunne lagres; avlesninger har egne tidspunkt |
| revisjonshistorikk ved korreksjon **og sletting**, med begrunnelse | konfliktvalget «korriger» og «slettet i SameieHub» |
| målerbytte (`RetiredAt`; unike indekser bare for målere i drift) og avstemming som ikke går på tvers | 4.6. I dag stopper de unike indeksene en ny undermåler for samme lader |
| `SerialNumber` | kontroll ved koblingen; finnes ikke i appen |
| `Source` på avlesningen | skille manuell, import og synkronisering |
| **korreksjon som beholder tidspunktet når det ikke endres** | i dag runder skjemaet tidspunktet ned til hele minutter (`ChargingInput.ToInputValue`), så en rettelse av verdien flytter også tidspunktet på en importert avlesning (I8) |

Hører til M5: `MeterExternalIds` (med periode), `ImportBatches`, `ImportedReadings` og det atomiske lagringskallet. M3 og M4 er ikke nødvendige for M5, men merkingen «underlaget er endret» kommer først med M4.

### Rettelser til V2_PLAN (rapportert, ikke utført)

| Sted | Forhold |
|---|---|
| statuslinjen, kapittel 8 (P0), M1-status; [ROADMAP.md](ROADMAP.md) | sier at M1 venter på godkjenning. M1 ble flettet 3. desember 2026 |
| 5.2 `MeterExternalIds` | unik (kilde, ekstern ID) kan ikke uttrykke målerbytte i en app som beholder GUID-en (4.6) |
| 6.1 | «serienummer … vises som kontroll»: appen har ikke serienummer; bare SameieHub kan ha det |
| 6.2 og 6.3 | `completedAt` og revisjon finnes ikke i appen eller filformatet i dag. De gjelder først M7 |
| 3.2 | tabellen utelater `OptionalPhotoReference` og `Settings` |

## 10. Beslutninger som krever godkjenning

| Nr | Spørsmål | Anbefaling | Trengs før |
|---|---|---|---|
| I1 | Skal appens `createdAt` foreslås som lesetidspunkt, og kan datoen overstyres? | ja til forslag med bekreftelse per runde; annen dato bare med begrunnelse | M5 |
| I2 | Historisk startrunde (samme som B13)? | utelates, med mindre du kan dokumentere dato | M5 |
| I3 | Mer enn tre desimaler: manuell verdi, eller øke presisjonen i SameieHub? | behold tre; utelat eller manuell verdi med begrunnelse | M5 |
| I4 | Målerkobling med gyldighetsperiode (avviker fra V2_PLAN 5.2)? | ja | M2 / M5 |
| I5 | Må alle uavklarte rader få et valg før import, og importeres resten alt-eller-ingenting? | ja | M5 |
| I6 | Ukjente felt i filen: advare eller avvise? | advare, siden appen selv ignorerer dem | M5 |
| I7 | Regelen for «trolig duplikat» (samme måler, dato og verdi)? | ja, alltid med valg | M5 |
| I8 | M2 skal bevare sekunder ved korreksjon? | ja | M2 |
| I9 | Ende-til-ende-kryptering og signatur i M7, med eventuelt bibliotek? | ja; bibliotek vurderes i M7a | M7a |
| I10 | PWA utenfor synkronisering? | ja | M7a |
| I11 | Skal synkroniserte runder bekreftes før import? | ja, i alle fall i piloten | M7c |
| I12 | Oppbevaringstid i tjenesten? | 90 dager | M7b |
| I13 | Ladeavlesning i privat repo etter planen i 7.3, med oppdiktede startdata (B12)? | ja, som eget prioritert oppdrag nå | P0 |
| I14 | Nye tabeller, ett nytt repository-grensesnitt i M5, og endringer i appen i M7? | godkjennes per milepæl | M5, M7 |

Fortsatt åpne i V2_PLAN og relevante her: **B8** (sletting med historikk), **B13**, **B14**, **B15**.
