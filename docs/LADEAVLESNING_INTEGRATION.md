# Integrasjon mellom SameieHub og Ladeavlesning – teknisk design

**Status 3. desember 2026:** designet og anbefalingene I1–I11, I13 og I14 er **prinsipielt godkjent**, og **I3, I9, I15–I19 og B8 er besluttet** med eierens presiseringer ([kapittel 10](#10-beslutninger-som-krever-godkjenning)). Oppbevaringstiden i I12 er ikke vedtatt. **M2a (4. desember 2026)** er flettet i SameieHub ([status](V2_PLAN.md#m2a-status)), og **M2b** er implementert og venter på gjennomgang ([status](V2_PLAN.md#m2b-status)). Import og synkronisering er ikke implementert, og hver milepæl godkjennes for seg. Dokumentet bygger på [V2_PLAN.md](V2_PLAN.md) (særlig M2, M5, M7 og sikkerhetsplanen) og utdyper den.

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
11. [Anlegg med ulikt antall undermålere](#11-anlegg-med-ulikt-antall-undermålere)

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
| SameieHub | `Domain/Meter.cs`, `MeterReading.cs` | `Meter`, `MeterReading.CheckKwh` | målertyper, 6 desimaler (3 før M2a), `MinReadAt`, `MaxKwh` |
| | `Domain/MeterHistory.cs` | `EnsureFits`, `Sort` | ingen like tidspunkter, aldri lavere enn tidligere eller høyere enn senere |
| | `Domain/ChargingService.cs` | `RegisterReadingSetAsync`, `CorrectReadingAsync`, `DeleteReadingAsync` | atomisk sett; fra M2a lagrer korreksjon historikk og sletting er logisk |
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
| Det finnes ingen anleggs- eller sameie-ID. En installasjon har ett målersett, laget av startdataene | appen er i praksis laget for ett anlegg ([11.9](#119-ladeavlesning-og-andre-anlegg)) |
| Antall desimaler har ingen øvre grense; visningen har minst to | se [4.3](#43-målerstand) |
| `Deserialize` ignorerer ukjente felt | egne tillegg i filen ville forsvinne ved en runde gjennom appen |

## 2. Feltmapping

**Eksisterende** = feltet finnes i fil og i SameieHub i dag. **M2/M5** = foreslått utvidelse i SameieHub. Appen endres ikke før M7.

| Ladeavlesning | SameieHub | Regel | Finnes |
|---|---|---|---|
| `meters[].id` | `MeterExternalIds.ExternalId` → `Meters.Id` / `PublicId` | kobles av brukeren til en **fysisk** måler, med gyldighetsperiode | M2 |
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
| `readings[].readingValueKwh` | `MeterReading.Kwh` | uendret verdi, inntil seks desimaler; se [4.3](#43-målerstand) | eksisterende / M2 |
| `readings[].lowerValueConfirmed` | vises ved konflikt | overstyrer aldri kronologiregelen | – |
| `readings[].note` | – | vises i forhåndsvisningen; kopieres ikke til `MeterReading.Notes` | – |
| `readings[].optionalPhotoReference` | – | importeres ikke | – |
| `schemaVersion`, `exportedAt` | `ImportBatches.SchemaVersion`, `ExportedAt` | sporbarhet | M5 |
| *(hele filen)* | `ImportBatches.ContentHash` | SHA-256 av filens byte | M5 |
| *(finnes ikke)* | `Meters.InstalledAt`, `RetiredAt` | når den fysiske måleren var i drift | M2 |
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
| `"readingValueKwh": 183.4567` | godtas uendret (I3, M2a) |
| `"readingValueKwh": 183.4567891` | mer enn seks desimaler: avlesningen blokkeres |
| `"readingValueKwh": 183.45600000` | godtas: sluttnuller endrer ikke verdien |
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
| inntil seks desimaler (utover sluttnuller) | lagres og vises **nøyaktig** (etter M2) |
| mer enn seks desimaler | blokkert til du velger: utelat, eller før inn en verdi du selv har kontrollert på måleren, begge med begrunnelse. **Verdien endres eller forkastes aldri uten spor:** originalteksten, valget, begrunnelsen og tidspunktet lagres i importloggen, og importen kan ikke bekreftes uten et valg. Ved synkronisering forblir meldingen uavklart til da. **Aldri avrunding** |
| negativ, eller 10 000 000 eller høyere | blokkert |
| lavere enn forrige eller høyere enn neste | konflikt, også når `lowerValueConfirmed` er sann. Kontrolleres mot **alt som finnes og alt i samme import** |
| lik forrige | gyldig (0 kWh) |

Ved konflikt på kronologi: **utelat**, **korriger den eksisterende** avlesningen med begrunnelse (M2), eller **registrer målerbytte** (4.6). Senere avlesninger av samme måler vurderes på nytt etter valget.

#### Presisjon (I3)

**Hva appen faktisk bruker.** Typen er `decimal`, inntasting og fil har ingen øvre grense, og visningen har minst to desimaler. I startdataene har ingen verdi mer enn to desimaler (bare antall desimaler er gjengitt her). Hvor mange desimaler de fysiske målerne viser, er ikke kartlagt. Dagens grense på tre dekker altså det som er observert, men ikke det appen tillater.

| | A: behold 3 | **B: utvid til 6 (valgt)** | C: ingen grense (inntil 28 sifre) |
|---|---|---|---|
| Validering | verdier fra appen kan blokkeres og må tastes på nytt | blokkerer bare usannsynlige verdier; fanger fortsatt innlimingsfeil | fanger ingen feil; fare for stille avrunding utover `decimal` |
| Lagring | uendret | ingen kolonneendring: `Kwh` lagres som tekst. Må bekreftes med test gjennom sikkerhetskopi og gjenoppretting | som B |
| Målerhistorikk | uendret | eksakt sammenligning. En verdi tastet med færre desimaler enn forrige kan bli «lavere» og vises som konflikt | som B, oftere |
| Visning | uendret | `ChargingText.Number` bruker `0.###` og **ville avrundet på skjermen**; korreksjonsskjemaet fylles med samme tekst og **ville lagret den avrundede verdien**. Begge må rettes | som B |
| Avstemming | uendret | summer og differanse er eksakte; differansen kan få seks desimaler | lange tall |
| Strømavregning (M4) | kWh med 3 × pris med 6 desimaler | kWh med 6 × pris med 6 desimaler; `decimal` holder. Bare **beløpet** rundes til øre (B6) | mulig tap i svært lange produkter |
| Kostnad | ingen nå; manuelt arbeid ved import | liten før M4; større etter at avregninger er godkjent | liten, men uten nytte |

**Besluttet: B, i M2a.** Endre `MeterReading.KwhDecimals` til 6 og `MaxKwh` til 9 999 999,999999, vis alle betydende desimaler, og behold dagens regel om å avvise framfor å avrunde. De eksisterende testene som krevde avvisning ved fire desimaler, ble endret i M2a. Endringen er billigst før det finnes avregninger. Hvor mange desimaler de fysiske målerne viser, skal bekreftes før ekte data tas i bruk.

### 4.4 Måler som ikke er koblet

- Importen oppretter aldri boenheter, ladere eller målere.
- Du kobler måleren til en eksisterende, oppretter den først i SameieHub, eller markerer den som «importeres ikke». Valget lagres.
- Forslag vises når ladenummeret er likt. Navn brukes ikke til matching.
- Type må passe (`Common` ↔ hovedmåler). To målere i appen kan ikke kobles til samme SameieHub-måler i samme periode.
- En kobling som har importerte avlesninger, redigeres ikke. Den avsluttes, og en ny opprettes.
- Markeres en aktiv **lader** i filen som «importeres ikke», krever det begrunnelse, og SameieHub varsler at den kan være en installert måler som mangler i anlegget ([11.6](#116-en-installert-måler-som-ikke-er-registrert)).
- Finnes det koblinger, og filen ikke har **noen** kjente måler-ID-er, stoppes importen til du bekrefter at filen gjelder dette sameiet. Filformatet har ingen anleggs-ID.

### 4.5 Duplikater, gjentatt import og korreksjon

Idempotensnøkkel: (kilde `Ladeavlesning`, avlesnings-ID). **Innholdsavtrykket** beregnes av måler-ID, runde-ID, verdi, `readingDate` og `createdAt`. Navn og notater inngår ikke.

| Funnet | Utfall |
|---|---|
| ukjent ID, ingen kollisjon | **ny** |
| kjent ID, samme avtrykk | **allerede importert**: ingenting skjer, heller ikke om du har korrigert verdien i SameieHub siden |
| kjent ID, avtrykk lik en **eldre** godtatt revisjon | **eldre versjon**: hoppes over |
| kjent ID, ukjent avtrykk | **konflikt**: behold, korriger med begrunnelse (ny revisjon), eller avvis. Valget huskes for dette avtrykket |
| kjent ID, avlesningen logisk slettet i SameieHub | vises som «slettet i SameieHub»; gjenopprettes bare etter uttrykkelig valg med begrunnelse |
| ukjent ID, samme måler og nøyaktig samme tidspunkt | konflikt |
| ukjent ID, samme måler, samme norske dato og samme verdi, uten ekstern kobling | **trolig duplikat** (f.eks. ført for hånd, eller ny installasjon av appen): du velger «koble til den eksisterende» (ingen ny rad) eller «egen avlesning» (I7) |
| ID som var importert før, mangler i en nyere fil | ingenting slettes; vises til orientering |

Gjelder korreksjonen en avlesning som inngår i en **godkjent avregning**, lagres historikken, avregningen merkes «underlaget er endret», og beløpene står (V2_PLAN 4.5).

#### Sletting (B8)

| Regel | Innhold |
|---|---|
| sletting er **logisk** | raden blir liggende med slettetidspunkt og **obligatorisk begrunnelse**; revisjonshistorikken lagres i samme transaksjon |
| virkning | slettede avlesninger teller ikke i kronologi, forbruk eller avstemming, og et nytt tidspunkt kan registreres på samme sted |
| visning | historikken viser dem, merket slettet |
| angre | gjenoppretting er en ny revisjon med begrunnelse, og kronologien kontrolleres på nytt |
| permanent fjerning | SameieHub får ingen funksjon for det. Data som inngår i en avregning, **skal ikke kunne fjernes permanent**; lagringen håndhever det med fremmednøkler uten kaskade |
| avregning | en godkjent avregning står uendret og merkes «underlaget er endret» (M4) |

Gjennomført i M2a: `DeleteReadingAsync` markerer avlesningen som slettet, og repositoryet har ingen metode som fjerner den.

### 4.6 Ufullstendig runde og målerbytte

- **Utkast** importeres aldri. De listes opp.
- En fullført runde dekker bare målerne som var aktive i appen. Målere i SameieHub som mangler, vises som **ikke avlest**, aldri 0. Utelater du en avlesning, merkes runden som delvis importert.
- **Målerbytte:** appen beholder samme GUID. I SameieHub (M2) avsluttes den gamle måleren med sluttverdi, og den nye opprettes med startverdi. Koblingen deles på byttetidspunktet: avlesninger før går til den gamle, fra og med til den nye. Verdiene fra før og etter sammenlignes aldri. Appens notat kan si at bytte har skjedd, men tolkes ikke automatisk.

**Krav til M2 (I4, godkjent prinsipielt):**

- hver **fysiske** måler har egen identitet (`PublicId`, serienummer, `InstalledAt`, `RetiredAt`);
- `MeterExternalIds` har **gyldighetsperiode** (`ValidFrom`, `ValidTo`), er unik på (kilde, ekstern ID, `ValidFrom`), og perioder for samme ekstern ID overlapper ikke;
- et målerbytte lagres som historikk: gammel måler, ny måler, tidspunkt, sluttverdi, startverdi og begrunnelse;
- forbruk regnes alltid innenfor **én** fysisk måler.

Implementert i M2b, se [ARCHITECTURE.md](ARCHITECTURE.md#fysiske-målere-og-målerbytte-m2b). Koblingene har i tillegg `RemovedAt` og begrunnelse, slik at en feil kobling kan fjernes uten å forsvinne.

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
- Per runde vises også **forventede, avleste og manglende** målere mot anleggsoppsettet på rundens dato ([11.5](#115-visning)).
- Eldre eksport enn forrige import gir en advarsel.
- Hver uavklart rad må få et valg («utelat» er et valg). Ingenting velges automatisk for konflikter.

### 5.4 Atomisk lagring

- Én SQLite-transaksjon for importbatch, nye målerkoblinger, runder, avlesninger, revisjoner og importrader.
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
| desimaler | «Målerstanden 183,4567891 har sju desimaler. SameieHub lagrer inntil seks og runder aldri. Utelat den, eller skriv inn verdien du har kontrollert.» |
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
- **Rotasjon:** nøkkel-ID i hver melding. PC-en kan lage ny nøkkel og beholde den gamle så lenge det finnes meldinger kryptert til den. Enhetsnøkkel byttes ved ny paring. Mistanke om kompromittering: trekk tilbake alt og par på nytt.
- PC-ens private nøkkel ligger **ikke** i databasen eller i databasens sikkerhetskopi.

#### Gjenoppretting etter PC-havari (I9)

| | **A: egen kryptert kopi av privat nøkkel** | B: ny paring og ny nøkkel | C: to mottakere (PC-nøkkel og frakoblet gjenopprettingsnøkkel) |
|---|---|---|---|
| Hva du må ta vare på | en kryptert nøkkelfil og en egen passfrase, atskilt | ingenting ekstra | en gjenopprettingsnøkkel som aldri ligger på PC-en etter oppsett |
| Meldinger i mellomleddet etter havari | **kan leses** av den nye PC-en | **kan aldri leses**; telefonene må sende på nytt | kan leses med gjenopprettingsnøkkelen |
| Importert etter siste databasekopi, men bare bevart i mellomleddet | kan hentes igjen innen oppbevaringstiden | tapt der; bare telefonen har dem | kan hentes igjen |
| Hvis telefonen også er borte | dataene i mellomleddet reddes | målingene er tapt | reddes |
| Ny risiko | kopien og passfrasen kan stjeles sammen, eller passfrasen glemmes | ingen ny hemmelighet | tyveri av gjenopprettingsnøkkelen; mer sammensatt kryptering |
| Ved rotasjon | ny kopi må lages, og gamle nøkler beholdes så lenge de trengs | enkelt | gjenopprettingsnøkkelen står; oftere uendret |
| Kompleksitet | lav | lavest | høyere |

**Godkjent som målarkitektur:** A, med B som reserve og som **påbudt ved tyveri**. Detaljene, med dokumentert gjenoppretting, behandles i M7a.

- Nøkkelkopien lages ved oppsett og ved hver rotasjon, krypteres med en passfrase brukeren velger, og oppbevares to steder utenfor PC-en, aldri sammen med passfrasen og ikke i databasekopien.
- Gjenoppretting **øves** før synkronisering tas i bruk, og SameieHub minner om det hvis kopien ikke er bekreftet.
- Er PC-en eller nøkkelkopien **stjålet**, brukes ikke kopien: ny nøkkel, tilbakekalling og ny paring. Meldinger til gammel nøkkel sendes på nytt fra telefonene.
- Uten brukbar kopi gjelder B: meldingene beholdes i mellomleddet merket «kan ikke leses», og slettes ikke før samme runde er mottatt på nytt og bekreftet, eller du har valgt det med begrunnelse.
- Telefonene beholder uansett alle sendte runder og kan sende historikken på nytt. Det er det siste sikkerhetsnettet i alle tre alternativene.
- C vurderes i M7a hvis rotasjon og øvelse viser seg tungvint.

Nøkkelen alene er ikke nok etter havari. En ny PC trenger også **databasen** (med listen over parede enheter og deres offentlige nøkler) og **administratortilgangen til sameiet** hos tjenesten. Den siste må kunne gjenopprettes med en engangskode laget ved oppsett og oppbevart frakoblet. Enheter paret etter databasekopien må pares på nytt. Ingen nøkler, koder eller tjenester opprettes nå.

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
| oppbevaring | se [6.6](#66-oppbevaring-og-sletting-i12) |
| logging | tidspunkt, enhets-ID, hendelse, statuskode. Aldri token, innhold eller målerverdier. Varsling ved gjentatte avviste kall |
| begrensninger | størrelse per melding, antall per enhet og tidsrom, sperre ved feil paringskode |
| sikkerhetskopi av tjenesten | daglig, kryptert; gjenoppretting prøvd |
| tjenesten gjenopprettes fra eldre kopi | tilbakekallinger kan gå tapt: SameieHub publiserer tilbakekallingslisten på nytt og kontrollerer uansett selv. Telefonene sender ukvitterte runder igjen |
| SameieHub gjenopprettes fra eldre kopi | meldinger som fortsatt ligger i tjenesten, hentes på nytt (krever nøkkelen, se 6.3); resten sendes på nytt fra telefonen («send historikk») |
| kontraktsversjon | ukjent versjon avvises tydelig; tjenesten oppgir eldste støttede |

### 6.6 Oppbevaring og sletting (I12)

**Oppbevaringstiden er ikke vedtatt. 90 dager er et foreløpig forslag.** Til en regel er godkjent, sletter systemet ingenting automatisk.

Grunnregel: **ingen uavklart måling slettes uten en dokumentert og godkjent regel.** «Avklart» betyr importert eller avvist med begrunnelse.

| Melding | I mellomleddet | I SameieHub | Forslag til regel for sletting i mellomleddet |
|---|---|---|---|
| ikke hentet | uavklart | – | aldri automatisk. Varsel etter 14 dager |
| lagret på PC, ikke behandlet | uavklart | innboks | aldri automatisk |
| **importert** | avklart | avlesning og importlogg | etter oppbevaringstiden, **og** PC-en har bekreftet en databasekopi tatt etter importen |
| **avvist** | avklart | importlogg med begrunnelse; innholdet beholdes | samme som importert, og telefonen har fått status |
| **krever manuell konfliktbehandling** | uavklart | innboks | aldri automatisk. Vises til den er avgjort |
| delvis importert runde | uavklart til alle rader er avgjort | begge deler | først når hele meldingen er avklart |
| fra tilbakekalt enhet | uavklart (karantene) | innboks hvis hentet | aldri automatisk |
| kryptert til tapt nøkkel | uavklart | – | først når samme runde er mottatt på nytt og avklart, eller du sletter med begrunnelse |
| tjenesten er full | – | – | nye leveranser avvises, og telefonen beholder dem. Gammelt fortrenges aldri |
| sameiet avslutter tjenesten | – | – | uavklarte meldinger hentes eller slettes uttrykkelig av deg først |

| Sted | Oppbevaring |
|---|---|
| sikkerhetskopier av tjenesten | egen, kort tid (forslag 30 dager). En slettet melding finnes der til kopien utløper; det opplyses. Innholdet er ende-til-ende-kryptert |
| SameieHubs database og kopier | importlogg og innboks følger databasen og beholdes så lenge måledataene gjør |
| telefonen | sender aldri sletting; lokale data beholdes |
| JSON-eksporter | brukerens ansvar; krypteres eller slettes etter import |

| Datatap | Gjenoppretting |
|---|---|
| tjenesten tapt | gjenopprett fra kopi; telefonene sender alt som ikke har status «Lagret på PC», og kan sende historikken |
| PC tapt | databasekopi, nøkkel (6.3), deretter hent fra tjenesten og be telefonene sende resten |
| telefon tapt | det som er «Lagret på PC» eller i tjenesten, er bevart; utsendte, ikke leverte runder er tapt uten egen eksport |
| PC og telefon tapt | databasekopi og meldingene i tjenesten, forutsatt nøkkelalternativ A eller C |

### 6.7 Endringer appen trenger (egen godkjenning, etter versjonskontroll)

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
| T24 | nøkler | den krypterte nøkkelkopien og passfrasen stjeles sammen | – | oppbevares atskilt; ved mistanke ny nøkkel og ny paring | CRYPTO | M7 |
| T25 | anlegg | en installert måler utelates, så differanse og avregning blir feil | tallet åtte er hardkodet | erklært antall, sperrene i 11.6, fysisk opptelling | – | M2, M4 |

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
| V0 | seks desimaler lagret, vist, korrigert (bare notat), kopiert og gjenopprettet | uendret verdi hele veien; sju avvises | D, I, W | M2 |
| V1 | seks desimaler, sluttnuller, sju desimaler, svært mange sifre, eksponent | godtatt, godtatt, blokkert, blokkert, avvist | D, I | M5 |
| V2 | lavere enn forrige, høyere enn neste, lik; begge i samme import | konflikt, konflikt, godtatt | D | M5 |
| V3 | `createdAt` samme og annen norsk dato, rundt midnatt | foreslått / må oppgis | D | M5 |
| V4 | vår- og høstovergang; framtid; før 2000 | avvist / valg / blokkert | D | M5 |
| V5 | historisk startrunde med og uten oppgitt dato | utelatt / importert med begrunnelse | D | M5 |
| M1 | ukoblet måler; feil type; lik ladenummer | holdes tilbake / avvist / bare forslag | D, W | M5 |
| M2 | målerbytte: avlesninger før og etter delt på to målere | ingen sammenligning på tvers; avstemming riktig | D, I | M2, M5 |
| D1 | samme fil to ganger; eldre fil etter nyere | ingen nye rader | I | M5 |
| D2 | endret verdi under samme ID; deretter den gamle fila | konflikt; eldre hoppes over | D, I | M5 |
| D3 | korrigert eller slettet i SameieHub, så ny import | aldri tilbakeført eller gjenskapt uten valg | I | M2, M5 |
| H4 | logisk sletting uten og med begrunnelse; angring; slettet rad i kronologi og avstemming; forsøk på permanent fjerning av data i avregning | avvist uten begrunnelse; historikk bevart; teller ikke; angring kontrolleres; stoppet av lagringen | D, I, W | M2, M4 |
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
| S8 | PC-havari med nøkkelkopi; uten kopi; stjålet PC | meldinger leses / beholdes og sendes på nytt / ny nøkkel | E | M7 |
| S9 | oppbevaringstiden utløper for importert, avvist, uavklart og konflikt | bare avklarte med bekreftet databasekopi kan slettes | I | M7 |
| S10 | full tjeneste; gjenopprettet tjeneste | nye avvises uten å fortrenge; ingen tap | I, E | M7 |

Testene for ulikt antall undermålere står i [11.10](#1110-plassering-i-m2-og-tester).

**K1:** eksemplet ble kjørt 3. desember 2026 gjennom en midlertidig kopi av `Backup`, `ReadingLogic` og dataklassene, utenfor begge prosjektene og uten startdataene. Resultatet var godkjent, med 2 målere, 3 runder og 5 avlesninger. Det er ikke en fast test ennå.

## 9. Avhengigheter til M2

M5 kan ikke bygges før disse er på plass:

| M2 må levere | Hvorfor M5 trenger det |
|---|---|
| `PublicId` på målere og avlesninger | stabile ID-er for kobling og importlogg, også etter gjenoppretting |
| fysiske målere med `InstalledAt` og `RetiredAt` | avlesningen må havne på riktig måler |
| `MeterExternalIds` med gyldighetsperiode | koblingen er en del av målerhistorikken |
| historikk ved målerbytte | sporbarhet og riktig avstemming |
| anleggsoppsett med forventet antall undermålere ([kapittel 11](#11-anlegg-med-ulikt-antall-undermålere)) | forhåndsvisningen kan vise hva som mangler |
| inntil seks desimaler (I3) | verdier fra appen bevares uten manuell omskriving |
| `ReadingRounds` | runden fra appen må kunne lagres; avlesninger har egne tidspunkt |
| revisjonshistorikk ved korreksjon og **logisk sletting**, med obligatorisk begrunnelse (B8) | konfliktvalget «korriger» og «slettet i SameieHub» |
| målerbytte (`RetiredAt`; unike indekser bare for målere i drift) og avstemming som ikke går på tvers | 4.6. I dag stopper de unike indeksene en ny undermåler for samme lader |
| `SerialNumber` | kontroll ved koblingen; finnes ikke i appen |
| `Source` på avlesningen | skille manuell, import og synkronisering |
| **korreksjon som beholder tidspunktet med sekunder og brøkdeler når tidspunktet ikke endres** (I8, godkjent prinsipielt) | i dag runder skjemaet tidspunktet ned til hele minutter (`ChargingInput.ToInputValue`), så en rettelse av verdien flytter også tidspunktet på en importert avlesning |

Hører til M5: `ImportBatches`, `ImportedReadings` og det atomiske lagringskallet. M3 og M4 er ikke nødvendige for M5, men merkingen «underlaget er endret» kommer først med M4.

Avvikene som ble funnet i [V2_PLAN.md](V2_PLAN.md) og [ROADMAP.md](ROADMAP.md) (M1-status, målerkobling med periode, serienummer, `completedAt` og revisjon, manglende felt i kartleggingen), er rettet i samme pull request som denne versjonen.

## 10. Beslutninger som krever godkjenning

«Prinsipielt godkjent» og «besluttet» er eierens godkjenninger 3. desember 2026. Ingen av dem gir tillatelse til å implementere; hver milepæl og delleveranse godkjennes for seg.

| Nr | Spørsmål | Beslutning eller anbefaling | Status | Trengs før |
|---|---|---|---|---|
| I1 | `createdAt` som forslag til lesetidspunkt? | forslag med bekreftelse per runde; annen dato bare med begrunnelse | prinsipielt godkjent | M5 |
| I2 | Historisk startrunde (B13)? | utelates, med mindre du kan dokumentere dato | prinsipielt godkjent | M5 |
| I3 | Presisjon | seks desimaler; ingen stille avrunding; høyere presisjon endres eller forkastes aldri uten spor ([4.3](#43-målerstand)) | **besluttet** | M2a |
| I4 | Fysiske målere, koblinger med periode, bytte, ingen forbruk på tvers | krav i M2 ([4.6](#46-ufullstendig-runde-og-målerbytte)) | prinsipielt godkjent, ført i V2_PLAN | M2b |
| I5 | Alle uavklarte rader får valg; alt eller ingenting | ja | prinsipielt godkjent | M5 |
| I6 | Ukjente felt i filen | advare | prinsipielt godkjent | M5 |
| I7 | «Trolig duplikat» | alltid med valg | prinsipielt godkjent | M5 |
| I8 | Korreksjon bevarer sekundene når tidspunktet ikke endres | krav i M2 | prinsipielt godkjent, ført i V2_PLAN | M2a |
| I9 | Nøkkelgjenoppretting | separat kryptert nøkkelkopi og dokumentert gjenoppretting som målarkitektur ([6.3](#63-kryptering-signatur-og-nøkler)) | **besluttet**; detaljer i M7a | M7a |
| I10 | PWA utenfor synkronisering | ja | prinsipielt godkjent | M7a |
| I11 | Synkroniserte runder bekreftes før import | ja, i alle fall i piloten | prinsipielt godkjent | M7c |
| I12 | Oppbevaring | regelsettet i [6.6](#66-oppbevaring-og-sletting-i12); **90 dager er bare et forslag** | **ikke vedtatt** | M7b |
| I13 | Ladeavlesning i privat repo (B12) | ja, som eget prioritert oppdrag | prinsipielt godkjent; ikke utført | P0 |
| I14 | Nye tabeller, grensesnitt og appendringer | godkjennes per milepæl | prinsipielt godkjent | M2, M5, M7 |
| I15 | Antall installerte undermålere | bekreftet antall med gyldighetsdato og historikk ([11.3](#113-foreslått-modell)) | **besluttet** | M2c |
| I16 | Overgang fra versjon 1 | åtte overføres automatisk bare når åtte er registrert; antallet bekreftes fysisk før reell avregning ([11.8](#118-overgang-fra-versjon-1)) | **besluttet** | M2c |
| I17 | Flere ladere per boenhet, fellesladere og målere uten lader | utsatt som funksjonalitet; arkitekturen skal kunne utvides ([11.11](#1111-utsatt-funksjonalitet-og-utvidbarhet-i17)) | **besluttet: utsatt** | senere |
| I18 | Sikringsskap | fleksibelt antall skap og undermålere per skap | **besluttet** | M2c |
| I19 | Inndeling av M2 | M2a, M2b, M2c og M2d, med egen godkjenning per delleveranse ([11.10](#1110-plassering-i-m2-og-tester)) | **besluttet** | M2 |
| B8 | Sletting av avlesninger | logisk, med obligatorisk begrunnelse og bevart historikk; data i avregning kan ikke fjernes permanent ([4.5](#sletting-b8)) | **besluttet** | M2a |

Fortsatt åpne i V2_PLAN og relevante her: **B13**, **B14** og **B15**.

### Før ekte data tas i bruk

Disse faktiske forholdene er **ikke** kartlagt og skal bekreftes ved anlegget. De hindrer ikke utvikling med oppdiktede data.

| Nr | Skal bekreftes | Hvorfor |
|---|---|---|
| E1 | hvor mange undermålere som fysisk er installert, og i hvilke skap | det bekreftede antallet (I15, I16) |
| E2 | hvor mange desimaler de fysiske målerne viser | at seks er nok (I3) |
| E3 | om det finnes en installert måler uten lader, for eksempel en reserve | den kan ikke registreres i M2 (I17). Finnes den, må I17 tas opp igjen før reell avstemming |

## 11. Anlegg med ulikt antall undermålere

**Problemet:** avstemmingen krever i dag åtte undermålere. Et sameie med to ladere får aldri en fullstendig avstemming, selv når alle målerne er avlest.

### 11.1 Hvor dagens løsning forutsetter et bestemt oppsett

| Sted | Forutsetning | Må endres |
|---|---|---|
| `ChargingFacility.ExpectedSubMeterCount = 8` | generelt krav | ja |
| `ChargingReconciler.Reconcile` | bruker 8 som standard; krever nøyaktig så mange, hver med egen lader. Parameteren `expectedSubMeters` finnes allerede | ja |
| `ChargingService.ReconcileAsync` | sender ikke antall, så 8 gjelder alltid | ja |
| `ReconciliationView.razor` | tekstene bygger på forventet antall | ja, ny visning |
| `ChargingIndex.razor` (oppsettsteksten) | «åtte undermålere, fire i hvert av to sikringsskap» | ja |
| `ReadingSetCreate.razor`, `ExpectedPerCabinet = 4` | «n av 4 registrert i dette skapet» | ja |
| `Meter.MinCabinetNumber` / `MaxCabinetNumber`, sjekkregelen i `SameieHubDbContext`, `ChargerForm`, `ChargerFieldMessages` | nøyaktig skap 1 eller 2 | ja (I18); migrering bygger tabellen på nytt |
| unike indekser: én lader per boenhet, én undermåler per lader, én hovedmåler | hindrer målerbytte; antall ladere kan ikke overstige boenheter | indeksene for måler endres; én lader per boenhet beholdes til I17 tas opp |
| sjekkregel: undermåler må ha lader | en installert måler uten lader kan ikke registreres | utsatt (I17) |
| sjekkregel: bare anlegg med `Id = 1` | ett anlegg per database | nei; ett sameie per database (V2_PLAN 12) |
| `DemoDatabaseSeeder` (8 boenheter, 8 ladere, 4 + 4) | demoinnhold | beholdes; får erklæringen 8 |
| tester: `ChargingExpectedSubMetersTests`, flere i `ChargingReconcilerTests`, `ChargingReadingSetTests`, `ChargingServiceTests`, `ChargingPersistenceTests`, `ChargingPagesTests` og demotestene | koder regelen eller demoen | regeltestene endres bevisst og rapporteres; demotestene står |
| dokumentasjon: `REQUIREMENTS.md`, `ARCHITECTURE.md`, `DEMO.md` | beskriver åtte | oppdateres i M2; historikken omskrives ikke |

### 11.2 Det som allerede er uavhengig

Oversikten, målerhistorikken, avlesningssettet og laderlisten teller det som er registrert. Boenheter kan være uten lader. Ingen kode utenom demoen krever åtte boenheter.

### 11.3 Foreslått modell

Tre begreper holdes atskilt:

| Begrep | Hva | Lagres |
|---|---|---|
| **målerplass** | stedet det måles, i dag laderen (eller hovedmåleren) | `EvCharger` |
| **fysisk måler** | apparatet på plassen i en periode | `Meter` med `PublicId`, serienummer, `InstalledAt`, `RetiredAt` |
| **erklært antall** | hvor mange undermålerplasser brukeren har bekreftet at er installert, fra en dato | ny tabell, f.eks. `FacilitySetups` (`ValidFrom`, `SubMeterCount`, `ConfirmedAt`, `PhysicallyVerifiedAt`, `Reason`); bare tillegg |

Bare å telle registrerte målere er ikke nok: da ville en uregistrert måler forsvinne fra avstemmingen. Det erklærte antallet er den uavhengige kontrollen som erstatter tallet åtte. Antallet utledes **aldri** av antall boenheter, ladere eller avlesninger.

### 11.4 Avstemmingsregel

En periode er **fullstendig** bare når alt dette stemmer:

1. Det finnes en erklæring som dekker hele perioden.
2. På ethvert tidspunkt i perioden er antall målerplasser med måler i drift lik det erklærte. (Et opphold under bytte på høyst toleransen, 24 timer, godtas.)
3. Hver fysiske måler som var i drift i en del av perioden, har gyldig startavlesning ved periodens start eller ved installasjonen, og gyldig sluttavlesning ved periodens slutt eller ved fjerningen, innen toleransen.
4. Hovedmåleren oppfyller det samme.

Forbruket på en plass med bytte er summen av **hver målers eget** forbruk. Gammel og ny målers verdier trekkes aldri fra hverandre. Manglende målinger estimeres aldri og regnes aldri som null. Er noe av dette brutt, vises ingen differanse.

Laderens status («ikke i bruk», «midlertidig deaktivert») fjerner **ikke** måleren fra avstemmingen. Bare at måleren fysisk tas ut (sluttavlesning og `RetiredAt`) og at erklæringen oppdateres, gjør det.

### 11.5 Visning

Avstemmingen, oversikten og forhåndsvisningen viser alltid:

| Tall | Betydning |
|---|---|
| **Forventet** | målerplasser som skal ha forbruk i perioden, også de som ikke er registrert |
| **Avlest** | plasser der alle målere i perioden er dokumentert |
| **Manglende** | forventet minus avlest, delt i «registrert, mangler avlesning» og «ikke registrert», med navn der de finnes |
| avvik | flere registrerte enn erklært vises særskilt som oppsettsfeil |

Fiktivt eksempel: «Forventet 5 · Avlest 3 · Manglende 2 (1 mangler sluttavlesning, 1 er ikke registrert). Differansen er ikke beregnet.»

### 11.6 En installert måler som ikke er registrert

| Sperre | Hva den fanger |
|---|---|
| erklært antall høyere enn registrert | måleren som er telt, men ikke lagt inn |
| endring av erklært antall krever dato og begrunnelse, og historikken vises | at antallet senkes ubemerket |
| fjerning av en måler endrer ikke erklæringen automatisk | at en måler «forsvinner» ved deaktivering |
| import: en aktiv lader i filen uten kobling gir varsel, og flere ladere i filen enn erklært gir stopp til det er avklart | at appen leser en måler SameieHub ikke kjenner |
| godkjenning av en reell avregning (M4) krever at antallet for perioden er bekreftet fysisk, og viser når | at en overført eller gammel erklæring brukes uten kontroll |

**Begrensning:** er en installert måler verken telt, registrert eller avlest i appen, kan ikke programmet oppdage den. Differansen mot hovedmåleren kan gi mistanke, men er ikke et bevis. En fysisk opptelling i skapene er den eneste sikre kontrollen.

### 11.7 Opprette, deaktivere og skifte uten tap av historikk

| Handling | Krever | Historikk |
|---|---|---|
| ny målerplass og måler | installasjonstidspunkt, startavlesning, oppdatert erklæring | tidligere perioder påvirkes ikke |
| lader ikke i bruk | statusendring | måleren er fortsatt forventet |
| måler tas ut | sluttavlesning, `RetiredAt`, begrunnelse, oppdatert erklæring | måler og avlesninger beholdes |
| målerbytte | sluttavlesning på gammel, startavlesning på ny, begrunnelse; erklæringen uendret | begge målere beholdes på plassen |

Ingen av delene sletter noe. En feilregistrert dato rettes med begrunnelse.

### 11.8 Overgang fra versjon 1

Ved oppgradering opprettes erklæringen 8, merket «overført fra versjon 1», **bare** når nøyaktig åtte undermålere er registrert. Da gir avstemmingen samme tall som før. Ellers opprettes ingen erklæring: avstemmingen er ufullstendig med meldingen «bekreft antall installerte undermålere», og du oppgir antall og fra hvilken dato. En overført erklæring er **ikke** fysisk bekreftet, og må bekreftes før en reell avregning kan godkjennes. `InstalledAt` for eksisterende målere settes ikke til registreringstidspunktet som om det var kjent; de regnes som i drift fra før den første avlesningen inntil du oppgir noe annet.

### 11.9 Ladeavlesning og andre anlegg

| Forhold i dag | Konsekvens |
|---|---|
| filformatet godtar 1–1000 målere med nøyaktig én aktiv fellesmåler | formatet er **ikke** begrenset til ett bestemt antall |
| målersettet lages av startdataene, og appen kan ikke legge til eller slette målere | et annet anlegg kan ikke settes opp i appen; det må gjenopprettes fra en håndlaget fil |
| ingen anleggs- eller sameie-ID i data eller fil | SameieHub kan ikke vite hvilket anlegg en fil gjelder, bare om måler-ID-ene er kjent |
| én installasjon har ett datasett | ett sameie per installasjon; en ny gjenoppretting erstatter alt |

Konsekvenser:

- Koblingene ligger i sameiets egen database, per ekstern måler-ID og periode. Antall koblinger er fritt.
- Målere appen ikke har (nye ladere), kan bare føres i SameieHub til appen kan legge dem til. De vises som manglende i den importerte runden til de er ført.
- For andre sameier trenger appen: oppsett av egne målere uten ekte startdata, måler- og byttefunksjon, og en anleggs-ID i en ny skjemaversjon. Det er appendringer som krever egen godkjenning, tidligst etter P0 og senest i M7. Paringen i M7 binder telefonen til ett sameie.
- M5 virker uten appendringer for anlegget appen allerede er satt opp for.

### 11.10 Plassering i M2 og tester

**Besluttet (I19):** M2 deles i fire leveranser i denne rekkefølgen, hver med egen godkjenning:

| Del | Innhold |
|---|---|
| M2a | `PublicId`, korreksjonshistorikk med begrunnelse, logisk sletting (B8), bevarte sekunder, presisjon (I3) |
| M2b | fysiske målere, `InstalledAt` og `RetiredAt`, målerbytte, koblinger med periode |
| **M2c** | **erklært antall, ny avstemmingsregel, tellingen i visningene, skap uten fast antall** (bygger på M2b) |
| M2d | avlesningsrunder (implementert 6. desember 2026; se [V2_PLAN.md](V2_PLAN.md#m2d-status)) |

Testene i M2c kjøres for anlegg med **2, 5 og 8** undermålere (parameterisert), med oppdiktede data. *(Implementert i M2c med 1, 4, 8 og 12 i domenetestene etter eierens oppdrag; se [V2_PLAN.md](V2_PLAN.md#m2c-status).)*

| Nr | Scenario, for hver av 2, 5 og 8 | Forventet | Nivå |
|---|---|---|---|
| N1 | alle erklærte registrert og avlest | fullstendig, riktig differanse | D, I |
| N2 | én mangler start- eller sluttavlesning | ufullstendig, 1 manglende, ingen differanse | D |
| N3 | én færre registrert enn erklært | ufullstendig, «ikke registrert» | D, W |
| N4 | én flere registrert enn erklært | ufullstendig, oppsettsfeil | D |
| N5 | lader «ikke i bruk» uten avlesning | fortsatt forventet | D |
| N6 | målerbytte midt i perioden, med og uten slutt- og startverdi | summert per måler / ufullstendig; aldri på tvers | D, I |
| N7 | ny plass midt i perioden med oppdatert erklæring | fullstendig med startverdi ved installasjon | D |
| N8 | måler tatt ut uten at erklæringen endres | ufullstendig | D |
| N9 | ingen erklæring for hele perioden | ufullstendig | D |
| N10 | visningen | forventet, avlest og manglende stemmer | W |

I tillegg: oppgradering fra versjon 1 med 8 og med færre registrerte målere (I), flere boenheter enn ladere (D), og at demoen fortsatt gir de samme tallene (I).

### 11.11 Utsatt funksjonalitet og utvidbarhet (I17)

Flere ladere per boenhet, fellesladere uten boenhet og installerte målere uten lader bygges ikke nå. Til da kan det ikke være flere ladere enn boenheter, så kravet om uavhengige antall gjelder bare nedover.

For at det skal kunne legges til senere uten omskriving, skal M2:

- telle og avstemme **målerplasser og fysiske målere**, aldri boenheter;
- holde avstemmingsregelen i `Domain` uten avhengighet til `HousingUnit`;
- samle koblingen mellom målerplass og lader ett sted, så en plass senere kan finnes uten lader;
- ikke legge inn nye regler eller indekser som forutsetter én lader per boenhet.

En senere utvidelse blir da en egen, godkjent migrering som gjør boenhet eller lader valgfri. Ingen tabeller eller felt lages på forhånd.
