# Krav

Hva SameieHub skal gjøre, og reglene per område. Alt under «Funksjonsomfang» er implementert. Valg og begrunnelser står i [ARCHITECTURE.md](ARCHITECTURE.md) og [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md).

## Formål

Et enkelt, lokalt program for administrasjon av et lite sameie med selveide boliger i tomannsboliger, egne husnummer, private uteområder og fellesarealer.

## Funksjonsomfang

| Område | Entiteter | Kort |
|---|---|---|
| Oversikt | (ingen egne) | det styret må følge opp nå |
| Boenheter | `HousingUnit` | register over boliger og eiere |
| Styresaker | `BoardCase` | saker med status, prioritet og vedtak |
| Oppgaver og vedlikehold | `TaskItem` | oppgaver med frist og status; vedlikehold er en kategori |
| Elbillading | `ChargingFacility`, `EvCharger`, `Meter`, `MeterReading` | manuelle avlesninger og avstemming |
| Møter | `Meeting` med agenda, deltakere, vedtak og referatversjoner | styremøter og årsmøter/sameiermøter |
| Sikkerhetskopi | (hele databasen) | lage, kontrollere og gjenopprette |

De fire første områdene var kravet til versjon 1.0. Elbillading og møter kom til underveis.

## Boenheter

Registrere, vise, redigere, søke etter, deaktivere/reaktivere og slette. Bare adressen er obligatorisk.

| Opplysning | Regel |
|---|---|
| Adresse | Obligatorisk, maks 200 tegn |
| Bolignummer (f.eks. H0101) | Valgfritt, maks 20 tegn |
| Seksjonsnummer | Valgfritt heltall 1–9999 |
| Boligtype | Valgfri: Tomannsbolig, Enebolig, Rekkehus, Leilighet, Annet |
| Areal | Valgfritt, større enn 0 og høyst 1000 m² |
| Eier 1 og eier 2: navn, telefon, e-post | Valgfritt. Navn maks 100 tegn, telefon 5–30 tegn (tall, mellomrom, + - og parenteser, minst 5 siffer), e-post maks 254 tegn og gyldig adresse |
| Merknader | Valgfritt, maks 2000 tegn |
| Aktiv/inaktiv | Standard aktiv |

- Maksimalt **to eiere**, som to enkle sett med felter. Det finnes ikke personregister, eierandeler eller eierskifter.
- **Deaktivering** beholder alle data og kan angres.
- **Permanent sletting** fjerner boenheten med eier- og kontaktopplysninger, krever bekreftelse og kan ikke angres. Den blokkeres når noe annet viser til boenheten.

## Styresaker

- Tittel (obligatorisk), beskrivelse, status (Ny, Under behandling, Vedtatt, Avsluttet), prioritet (Lav, Normal, Høy), møtedato, vedtak, merknader og valgfri kobling til én boenhet (ingen kobling = hele sameiet).
- Nye koblinger kan bare gå til en aktiv boenhet.
- Vedtaksdatoen er valgfri, kan bare finnes sammen med et vedtak og fjernes når vedtaket fjernes.
- Sletting blokkeres når oppgaver eller møter viser til saken.
- Programmet lagrer når saken ble opprettet og sist endret, men **ikke endringshistorikk**.

## Oppgaver og vedlikehold

- Tittel (obligatorisk), beskrivelse, kategori (Generell, Vedlikehold), status (Ikke startet, Pågår, Fullført), prioritet (Lav, Normal, Høy), frist, ansvarlig, valgfri kobling til boenhet og/eller styresak og merknader.
- En oppgave er **forfalt** når den ikke er fullført og fristen er før dagens norske dato. Forfall beregnes og lagres ikke.
- Boenheter og styresaker med oppgaver kan ikke slettes før koblingene er fjernet.

## Elbillading

- Ett felles ladeanlegg med én hovedmåler og høyst én lader med egen undermåler per boenhet, fordelt på sikringsskap. Antallet undermålere og skap er ikke fast: eieren oppgir hvor mange som er installert, med gyldighetsdato og begrunnelse, og tidligere oppgaver bevares. Anlegget i versjon 1 hadde åtte undermålere.
- Målerstander registreres manuelt som akkumulerte verdier. Forbruk er differansen mellom to avlesninger.
- Et tomt felt i en avlesningsrunde betyr «ikke avlest», aldri 0. Tid skrives som norsk tid og lagres som UTC. Korrigering og sletting kontrollerer kronologien.
- Målerstander lagres med inntil seks desimaler og rundes aldri; flere desimaler avvises.
- Korrigering, sletting og gjenoppretting krever begrunnelse, og tidligere verdier bevares i en endringshistorikk. Sletting er logisk: avlesningen tas ut av beregningene, men fjernes ikke.
- Målere og avlesninger har stabile offentlige ID-er.
- **Fysiske målere:** hver måler har egen identitet, serienummer og periode i drift. Ukjente opplysninger står som ukjent. Et målerbytte krever begrunnelse, lagres alt eller ingenting og beholder den gamle målerens historikk. Et feil bytte annulleres med begrunnelse. Annulleringen sletter eller endrer aldri en avlesning som er registrert utenom byttet.
- Forbruk regnes aldri mellom målerstander fra to fysiske målere. Mangler slutt- eller startavlesning ved et bytte, er perioden ufullstendig.
- Koblinger til andre kilders måler-ID-er har gyldighetsperiode og overlapper ikke.
- **Avlesningsrunder (M2d):** en runde samler avlesningene av målerne som skal leses av på ett tidspunkt (hovedmåleren og undermålerne i drift da), med tilstandene utkast, fullført og avbrutt. Antall forventede, avleste og manglende vises. Et utkast kan lagres og fortsettes senere. En runde fullføres bare når alle forventede målere er avlest, verdiene er markert som kontrollert, og antallet undermålere stemmer med oppgitt antall. Manglende avlesning er ikke 0 og estimeres aldri. Avlesningene beholder egen ID og historikk. Rettelser etter fullføring krever begrunnelse og bevares. En avbrutt runde tar avlesningene den selv registrerte ut av beregningene, med begrunnelse. En avlesning som fantes fra før og ble knyttet til runden på forespørsel, endres aldri av at runden åpnes eller avbrytes.
- **Avstemming:** differanse = hovedmålerens forbruk − summen av undermålernes. Den er bare fullstendig med hovedmåler og alle undermålere som er oppgitt i perioden, med dokumentert forbruk; ellers vises forventet, avlest og manglende, og differansen vises ikke. Et antall som ikke er kontrollert ved anlegget, er merket. Manglende verdier estimeres aldri.

## Møter

Styremøter og årsmøter/sameiermøter med agenda, deltakere, referat, forslag og vedtak, statuser med låsing, bevarte referatversjoner og oppfølgingsoppgaver. Reglene og datamodellen står i [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md).

## Oversikt

Forsiden viser forfalte oppgaver, åpne oppgaver og åpne styresaker som lenker, oppgaver som må følges opp, kommende saker med møtedato og en statuslinje for elbillading. En «åpen styresak» er ikke avsluttet; en «åpen oppgave» er ikke fullført. Oversikten endrer aldri data. Møter vises ikke her.

## Ikke-funksjonelle krav

| Krav | Status |
|---|---|
| Kjøre lokalt på Windows uten Visual Studio, .NET SDK og internett | Oppfylt av den selvstendige Windows-versjonen. Ikke prøvd på en ren maskin, og ikke utgitt. |
| Én lokal bruker uten innlogging | Oppfylt |
| Sikkerhetskopi og gjenoppretting av dataene | Oppfylt, se [brukerveiledningen](BRUKERVEILEDNING.md) |
| Personopplysninger bare i den lokale databasen; aldri i logger, tester, demodata eller commits | Regel i prosjektet; tester og demo bruker fiktive data |

Databasen og sikkerhetskopiene er **ikke kryptert**. Praktisk bruk må følge gjeldende personvernkrav (formål, tilgang og sletting).

## Utenfor omfanget

Økonomi og felleskostnader, flere brukere og innlogging, dokumentarkiv, ekstern tilgang, flere sameier, eksterne integrasjoner, egen modell for carport, automatisk avlesning eller fjernstyring av ladere, fakturering av ladestrøm, innkalling og e-post, og eksport eller utskrift av referater. Mulige senere planer står i [ROADMAP.md](ROADMAP.md).
