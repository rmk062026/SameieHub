# UI-design

## Prinsipper
- Norsk grensesnitt, enkelt og rolig: lys bakgrunn, mørk sidemeny, én aksentfarge, lite animasjon.
- Bootstrap 5 (følger malen) + egen CSS. Ingen UI-bibliotek.
- Konsekvent mønster per område: **liste → registrer → rediger**, med tydelig vei tilbake.
- Tilgjengelighet: synlig fokusmarkering, tastaturnavigasjon, `label` på alle felt, `role="alert"`/`role="status"` på meldinger, tabell med `caption` og `scope`.

## Struktur
```
Components/
  Layout/    MainLayout, NavMenu (sidemeny/mobilmeny), ReconnectModal, ShutdownControl, ShutdownNotice
  Shared/    PageHeader, DetailItem, Disclosure, MoreMenu, QuickTabs, ActiveFilters, ActionFeedback, ScopeField
  Pages/     Dashboard, Om, HousingUnits/, BoardCases/, Meetings/, TaskItems/, Charging/, Settings/
wwwroot/app.css  designvariabler og felles stiler
```
`Shared/ComingSoon.razor` ligger igjen fra tidlig i prosjektet og brukes ikke.

## Navigasjon og ruter
| Rute | Side | Status |
|---|---|---|
| `/` | Oversikt | Funksjonell (R1) |
| `/boenheter` | Oversikt | Funksjonell |
| `/boenheter/ny` | Ny boenhet | Funksjonell |
| `/boenheter/{id}` | Detaljvisning | Funksjonell |
| `/boenheter/{id}/rediger` | Rediger alle opplysninger | Funksjonell |
| `/styresaker` | Oversikt | Funksjonell |
| `/styresaker/ny` | Ny styresak | Funksjonell |
| `/styresaker/{id}` | Detaljvisning med status og vedtak | Funksjonell |
| `/styresaker/{id}/rediger` | Rediger | Funksjonell |
| `/oppgaver` | Oversikt | Funksjonell |
| `/oppgaver/ny` | Ny oppgave (`?boenhet=` og `?styresak=` forhåndsvelger) | Funksjonell |
| `/oppgaver/{id}` | Detaljvisning med hovedhandling, status og sletting | Funksjonell (R2) |
| `/oppgaver/{id}/rediger` | Rediger | Funksjonell |
| `/elbillading` | Oversikt (oppsett av anlegg, tall, hovedmåler, siste avstemming, ladere) | Funksjonell |
| `/elbillading/ny` | Ny lader (`?boenhet=` forhåndsvelger) | Funksjonell |
| `/elbillading/{id}` | Lader med undermåler og avlesninger | Funksjonell |
| `/elbillading/{id}/rediger` | Rediger lader og sikringsskap | Funksjonell |
| `/elbillading/anlegg` | Anlegg: boenheter, ladere og målere, sikringsskap, oppgitt og kontrollert antall, skjema og historikk (M2c) | Funksjonell |
| `/elbillading/runder` | Avlesningsrunder: liste med status og antall forventet, avlest og manglende, og skjema for ny runde (M2d) | Funksjonell |
| `/elbillading/runder/{id}` | Én runde: tall, målere med avlest eller mangler, registrering per måler, kontroll, fullføring og avbrudd (M2d) | Funksjonell |
| `/elbillading/avlesning` | Ny avlesning: hovedmåler og undermålere | Funksjonell |
| `/elbillading/avstemming` | Avstemming for valgt periode | Funksjonell |
| `/elbillading/maler/{id}` | Historikk for en måler | Funksjonell |
| `/moter`, `/moter/ny`, `/moter/{id}`, `/moter/{id}/rediger` | Møter, se [Møter](#møter) | Funksjonell |
| `/innstillinger/sikkerhetskopi` | Lag og last ned sikkerhetskopi; kontroller, bekreft og forbered gjenoppretting; resultat etter omstart | Funksjonell |
| `/om` | Om SameieHub: versjon, lokal lagring, hvor hjelp finnes (M8-5) | Funksjonell |

Sidemeny på bred skjerm (≥ 768 px); på smal skjerm en toppstripe med menyknapp.

### Navigasjonsregler (M5D-R6)
- **Hovedmeny, i denne rekkefølgen:** Oversikt, Styresaker, Møter, Oppgaver, Boenheter, Elbillading, og «Sikkerhetskopi» adskilt nederst (egen strek; på bred skjerm nederst i sidemenyen). Ingen fast bunnmeny.
- **Aktiv side** markeres med `NavLink` (prefikssamsvar), så riktig punkt er markert også på detalj-, registrerings- og redigeringssider. Dette er kontrollert for alle rutene i tabellen over.
- **Bunnfelt i menyen (M8-5):** under hovedmenyen, adskilt av plass, står «Om SameieHub» (en lenke til `/om`, markeres aktiv som andre punkter) og, bare i Windows-modus, «Avslutt SameieHub». Avslutt er en **knapp** (omrisset, dempet, ikke rød: den sletter ingenting). Den åpner et spørsmål i menyen med «Avslutt» og «Avbryt»; fokus settes på «Avbryt», Escape avbryter, og fokus går tilbake til knappen. På smal skjerm ligger bunnfeltet i den utvidede menyen, og alle knapper er minst 44 px høye. I utviklingsmodus vises ikke Avslutt. Ingen nye hovedmenypunkter.
- **Avslutningsmelding (M8-5):** etter bekreftelse byttes hele siden (i alle åpne faner) med et enkelt kort: «SameieHub avsluttes» eller «SameieHub starter på nytt», med hva brukeren gjør videre. Gjenkoblingsdialogen skjules, så meldingen står igjen når programmet er borte. Er en gjenoppretting klargjort, står det at den gjennomføres ved neste oppstart.
- **Hopp til innhold:** den første lenken på hver side (synlig bare ved fokus) flytter fokus til innholdet, så tastaturbrukere slipper å tabbe gjennom menyen.
- **Faner** (`QuickTabs`) er vanlige lenker eller knapper med `aria-current` eller `aria-pressed`. De er ikke ARIA-faner (`role=tab`), fordi de bare navigerer mellom sider eller bytter visning i en liste.
- **Ordlyd:** oppretting heter «Ny oppgave», «Ny styresak», «Ny boenhet», «Ny lader» og «Ny avlesning» (knapper, sidetitler og faner). Skjemaer lagrer med «Lagre» (oppretting) eller «Lagre endringer» (redigering) og har «Avbryt». «Gjelder» brukes for boenhetstilknytning, og «Oversikt» for forsiden (ikke «Dashboard»). Setninger kan fortsatt si «registrert» om noe som er lagret. «Registrer vedtak» er en handling i en styresak, ikke oppretting av en ny post.
- **Knapper:** hovedhandlingen står til høyre i sidetoppen og er den eneste fylte knappen. «Rediger» er en omrisset knapp til venstre for den på alle detaljsider, «Flere handlinger» står mellom dem, og «Slett» ligger alltid adskilt nederst på siden med bekreftelse. «Tilbake» er lenken øverst til venstre («Tilbake til saken», «Oppgaver» …). I skjemaer står «Lagre» først og «Avbryt» ved siden av.
- **«Flere handlinger» (`MoreMenu`):** åpnes og lukkes med Enter eller mellomrom, og punktene nås med Tab. Escape lukker og setter fokus tilbake på knappen. Et klikk utenfor, eller å tabbe ut av menyen, lukker den. Når et punkt er brukt, lukkes menyen og fokus står på knappen. På smal skjerm (under 576 px) ligger den åpne menyen i sidens flyt og skyver knappene under seg ned i stedet for å dekke dem. Dette er løst med et lite skript (`MoreMenu.razor.js`) som bare brukes av denne komponenten; selve menyen er et `details`-element.
- **Smal skjerm og berøring:** under 992 px er alle knapper minst 44 px høye. Lister med `table-cards` blir kort under 992 px (tidligere 576 px, fordi «Fullfør» ble klippet på nettbrett). Kortlistene bruker aldri vannrett rulling. Tabeller med målerdata beholdes som tabeller og ruller sideveis i sitt eget kort, med en myk skygge på kanten der flere kolonner finnes. Ingen side ruller sideveis.
- **Mobilmenyen (R7):** hamburger-knappen har `aria-expanded` og `aria-controls`. Escape lukker menyen og setter fokus tilbake på knappen (Blazor `@onkeydown` på sidemenyen, uten skript), og menyen lukkes også når siden byttes, uansett hvordan. Den lukkede menyen er `display: none` på smal skjerm, så lenkene får ikke tastaturfokus. Den åpne menyen ligger i sidens flyt og dekker ingen kontroller.
- **Feilmeldinger ved felt (R7):** hver `ValidationMessage` har `role="alert"` (annonseres når den vises). Blazor setter `aria-invalid="true"` på feltet, og fokus flyttes til første ugyldige felt ved innsending. Meterfeltene i en ny avlesning har i tillegg `aria-describedby` til feilteksten. Vanlige felt har ikke `aria-describedby` til feilen (meldingen ligger rett under feltet).
- **Menypunkter og kortlister (R7):** punktene i «Flere handlinger» er minst 44 px høye under 992 px. Avlesningshistorikken per måler er kort på smal skjerm (som resten), med «Korriger» og «Slett» i et eget, umerket felt, slik at de ikke ligger utenfor skjermen.
- **Standard sortering av åpne styresaker (R7):** i UI-laget vises saker med møtedato i dag eller senere først (nærmest først), deretter saker uten dato, og til slutt saker med passert registrert møtedato (nyeste først). Ingen saker skjules. Velger brukeren «Møtedato» selv i «Flere filtre», gjelder domenets rekkefølge (eldste først). Domenets sorteringsregler er ikke endret.
- **Kjente begrensninger (tilgjengelighet):** programmet er ikke testet med ekte skjermleser. Feilmeldinger ved vanlige felt er ikke koblet til feltet med `aria-describedby`. Fokusmarkering og kontrast er målt og vurdert i nettleser, ikke revidert mot WCAG med verktøy. Trykkflater er målt i emulert vindu, ikke på en fysisk telefon. På skrivebord (over 992 px) er knappene musestørrelse.

## Stil
- Farger og radius er CSS-variabler i `:root` i `app.css` (`--sh-primary`, `--sh-sidebar`, …). Endre der for å endre hele designet.
- Layout-stiler ligger i `*.razor.css` (Blazor CSS-isolasjon); felles stiler (knapper, kort, tabell, skjema) i `app.css`.
- Ikoner er små inline SVG-er i `NavMenu.razor`.
- Statusmerkelapper (`.status-badge`) har alltid tekst; fargen er bare en hjelp. Styresaker: Ny (blå), Under behandling (gul), Vedtatt (grønn), Avsluttet (grå); prioritet: Lav (grå), Normal (blå), Høy (rød).

## Boenheter
- **Oversikt:** tre tall (registrerte, aktive, inaktive), søkefelt, filter Aktive/Inaktive/Alle (standard: Aktive) og liste med adresse (lenke til detaljsiden, bolignummer bare når det ikke allerede står i adressen), eier (begge navn, «Navn 1 og Navn 2», eller «Ikke registrert») og status (R7). Ingen «Åpne»/«Rediger» per rad: adressen åpner boenheten, og «Rediger» ligger på detaljsiden. Seksjon vises på detaljsiden, men søket finner den fortsatt. Sortert på adresse med tall i naturlig rekkefølge («2A» før «10B»). Under 992 px blir hver boenhet et kort (`table-cards`). Egne tomtilstander for tom database og for ingen treff («Nullstill søk og filter»), pluss lastetilstand og feilmelding med «Prøv igjen».
- **Detaljvisning:** kort for boliginformasjon, eier og kontakt, og merknader. Manglende valgfrie felt vises som «Ikke registrert». Eier 2 vises bare når den er registrert (da merkes eierne «Eier 1»/«Eier 2»). Telefon og e-post er lenker. Knappene Rediger og Deaktiver/Reaktiver ligger i toppen, med tilbakemelding etter statusendring.
- **Skjema (registrer og rediger):** felles `HousingUnitForm` med tre grupper: Boliginformasjon, Eier og kontaktinformasjon, Andre opplysninger. Passende inputtyper (tall, `tel`, `email`, nedtrekksliste, flerlinjet tekst). Eier 2 skjules bak «+ Legg til eier 2» og kan fjernes med «Fjern eier 2» (fjerner bare eier 2). Feil vises ved feltet på norsk, verdiene beholdes, og knappen låses mens lagring pågår.
- **Etter lagring:** brukeren sendes til detaljsiden med melding (`?status=opprettet` / `?status=endret`).
- **Status:** «Aktiv»/«Inaktiv» vises som tekst i en farget merkelapp (fargen er bare en hjelp).
- **Rendermodus:** Interactive Server uten prerendering, slik at data hentes én gang per side.

## Sletting av boenhet (M1F)
- Nederst på detaljsiden ligger et eget kort, «Slett boenhet», med en rød (farevarslende) knapp. Knappen sletter ikke selv.
- Et klikk åpner en bekreftelse (`role="alertdialog"`) med adressen i overskriften, advarselen «Dette kan ikke angres», og at eier- og kontaktinformasjon også slettes. Valgene er «Ja, slett permanent» og «Avbryt». Avbryt lukker bekreftelsen uten å slette noe. Knappene låses mens sletting pågår.
- Ved suksess går brukeren til oversikten med meldingen «Boenheten er slettet permanent.» (`?status=slettet`).
- Feil vises i kortet: «knyttet til styresaker eller oppgaver» (blokkert, med forslag om å fjerne koblingene eller deaktivere), «finnes ikke lenger» og en generell databasefeil.
- Deaktiver/Reaktiver finnes fortsatt øverst og er den anbefalte måten å skjule en boenhet på.

## Styresaker (M2D)
- **Liste (R3):** hurtigvalgene «Åpne» (alle saker som ikke er avsluttet, også vedtatte), «Vedtatt» og «Avsluttet» med antall, med en kort forklaring av hva «Åpne» betyr. Søk (saksnummer som `#12` eller `12`, tittel og beskrivelse) og en lukket del «Flere filtre» med status, prioritet, boenhet (inkludert «Hele sameiet») og sortering. Å velge en bestemt status der erstatter hurtigvalget (alle statuser kan nås, også «Alle (også avsluttede)»). Aktive filtre vises som merker som kan fjernes, «Viser x av y styresaker» står alltid over listen, og en tom liste forklarer at saker finnes. Raden viser sakstittel (lenke) med «Høy prioritet» som merke, hva saken gjelder (boenhet som lenke eller «Hele sameiet»), registrert møtedato («Ingen møtedato» hvis ingen) og status. Saksnummer, prioritet (unntatt Høy), tidsstempler og knapper per rad vises ikke. Standard sortering er møtedato (nærmeste først, saker uten dato sist) for «Åpne» og sist oppdatert for de andre visningene; alle sorteringer finnes fortsatt. Tabellen bruker `table-cards` på smal skjerm. Hovedhandlingen er «Ny styresak».
- **Skjema (registrer og rediger):** tittel (obligatorisk), beskrivelse, prioritet, møtedato, tilknyttet boenhet og merknader. Boenhetsvalget har «Hele sameiet (ingen boenhet)» og aktive boenheter. Ved redigering vises en senere deaktivert, koblet boenhet fortsatt som valgt og merket «(inaktiv)»; andre inaktive boenheter tilbys ikke. Feil vises ved feltet på norsk, og verdiene beholdes.
- **Detaljside (R3):** øverst tittel og handlinger: «Rediger», «Flere handlinger» (alle andre statuser som «Sett status til …»; lukkes etter bruk) og én hovedhandling som følger saken: «Start behandling» (Ny), «Registrer vedtak» (Under behandling uten vedtak), «Marker som vedtatt» (Under behandling med vedtak), «Avslutt saken» (Vedtatt) og «Gjenåpne saken» (Avsluttet; gir «Under behandling», og meldingen sier det). Under: status (med «Høy prioritet»), registrert møtedato (en dato registrert på saken, ikke en bekreftet møteinnkalling), «Gjelder» (boenhet som lenke eller «Hele sameiet») og beskrivelse. **Vedtak:** vedtaksteksten og «Vedtaksdato» står i en tydelig boks; mangler vedtak, står det at en sak bare kan settes til «Vedtatt» når et vedtak er registrert. «Registrer vedtak»/«Endre vedtak» åpner skjemaet (tekst, vedtaksdato, «Lagre vedtak», «Avbryt» og «Fjern vedtak»), og tekstfeltet får fokus. Reglene er uendret (Vedtatt krever vedtak, vedtak kan ikke fjernes mens saken er vedtatt). **Oppgaver til saken:** «(x av y fullført)», en kort liste med tittel (lenke), ansvarlig, frist og status, og «Ny oppgave» som foreslår saken (oppgaven kan fortsatt knyttes til en annen boenhet). Er alle oppgavene fullført og saken ikke avsluttet, står et diskret forslag om å vurdere avslutning; saken endres aldri automatisk. «Detaljer» (lukket, med oppsummering) har saksnummer, prioritet, merknader, opprettet og sist oppdatert. Bekreftelser og feil vises ved handlingen (i overskriften eller i vedtaksdelen). Sletting ligger adskilt nederst med bekreftelse. Datoene i listen og oversikten er bare registrerte møtedatoer; det finnes ingen møtemodell.
- **Sletting:** som for boenheter: knapp i et eget kort, bekreftelse med sakens tittel og «Dette kan ikke angres», Avbryt endrer ingenting, og melding i oversikten etter sletting. Hvis saken er knyttet til oppgaver blokkeres sletting med en forståelig melding (via `BoardCaseInUseException`; testet mot ekte oppgaver i M3C).
- **Boenhetens detaljside** har en seksjon «Styresaker» med saksnummer, tittel (lenke) og status, eller en kort tomtilstand. For aktive boenheter har seksjonen knappen «Registrer styresak», som åpner registreringssiden med boenheten forhåndsvalgt (`?boenhet=`). Inaktive boenheter har ikke knappen. Registreringssiden velger bare en boenhet som finnes og er aktiv, og viser ellers en gul merknad.

## Oppgaver (M3D)
- **Oversikt (R2):** hurtigfanene «Åpne», «Forfalte» og «Fullførte» med antall (Åpne = ikke startet og pågår; Forfalte = ikke fullførte med frist før i dag; Fullførte = status Fullført), ett søkefelt (oppgavenummer som `#12` eller `12`, tittel, beskrivelse og ansvarlig) og en lukket del «Flere filtre» med status, kategori, prioritet, boenhet, styresak og sortering. Å velge en bestemt status der erstatter hurtigvalget («Følger valgt visning» går tilbake). Aktive filtre vises som merker som kan fjernes, og «Viser x av y oppgaver» står alltid over listen. Er listen tom, står det at sameiet har oppgaver og hvilke valg som skjuler dem, med «Nullstill søk og filtre». Når alle oppgaver er fullført, tilbys «Vis også fullførte». Hovedhandlingen er «Ny oppgave».
- **Sortering:** «Frist (nærmeste først)» er standard: ikke fullførte oppgaver med nærmeste frist først (forfalte havner dermed øverst), deretter oppgaver uten frist (nyeste først), og fullførte sist. Dessuten nyeste først, eldste først, prioritet (høyest først, så nærmeste frist) og tittel.
- **Rader:** tittel (lenke til oppgaven; «Høy prioritet» som merke), under den hva oppgaven gjelder (styresak og/eller boenhet som lenker, ellers «Hele sameiet»), ansvarlig («Ikke tildelt» hvis ingen), frist med «Forfalt»/«Frist i dag», status og én handling: «Fullfør» (eller «Gjenåpne» for fullførte). Kategori, normal prioritet og oppgavenummer vises ikke i listen. Tabellen bruker `table-cards`: på smal skjerm (under 576 px) blir hver rad et kort med ansvarlig, frist og status under tittelen og uten vannrett rulling.
- **Frist og forfall:** «Forfalt» og «Frist i dag» vises som tekst i et merke (farge er bare et hint). Fullførte oppgaver er aldri forfalt. «I dag» er norsk kalenderdato (`TaskItemService.GetToday()`), også nær midnatt. Forfall beregnes med `TaskItem.IsOverdue` og lagres ikke.
- **Skjema (registrer og rediger):** tittel (obligatorisk), beskrivelse, kategori, prioritet, frist (datofelt), ansvarlig, boenhet, styresak og merknader. Feilmeldinger vises ved riktig felt via `ArgumentException.ParamName`. Knappen deaktiveres mens lagring pågår, så dobbel innsending ikke lager to oppgaver. Etter registrering vises detaljsiden med «Oppgaven er registrert.»
- **Koblinger:** boenhetsvalget har «Ingen boenhet» og aktive boenheter; ved redigering vises en senere deaktivert, allerede koblet boenhet som «(inaktiv)», men andre inaktive enheter tilbys ikke. Styresaksvalget har alle styresaker, også avsluttede. Begge kan fjernes. Boenhet og styresak trenger ikke høre sammen, og ingenting kopieres automatisk.
- **Detaljside (R2):** øverst tittel og handlinger: «Rediger», «Flere handlinger» (sett status til «Ikke startet» eller «Pågår»; lukkes etter bruk) og hovedhandlingen «Marker som fullført» (eller «Gjenåpne oppgaven»). Under: status (med «Høy prioritet»), frist med forfallsmerke, ansvarlig, «Gjelder» (boenhet som lenke eller «Hele sameiet»), styresak som lenke, og beskrivelsen. «Detaljer» (lukket, med oppsummering) inneholder oppgavenummer, kategori, prioritet, merknader, opprettet, sist oppdatert og fullført-tidspunkt. Bekreftelser og feil vises rett under overskriften.
- **Fullføring og angring:** fullføring fra listen eller detaljsiden går via `TaskItemService.ChangeStatusAsync`. Raden blir stående på samme plass med meldingen ««Tittel» er fullført.» og «Angre» til personen endrer visningen. «Angre» setter oppgaven tilbake til statusen den hadde (Ikke startet eller Pågår) og sier det uttrykkelig; det er ingen ny domeneregel, bare en ny statusendring (oppdatert-tidspunktet endres). «Gjenåpne» setter statusen til «Pågår» og meldingen sier det; den har ingen «Angre» (oppgaven kan fullføres igjen). Knappen er deaktivert mens lagring pågår (dobbeltklikk gir én endring). Feil vises ved oppgaven (`role=alert`) og forsvinner ikke før de lukkes.
- **Sletting:** som for boenheter og styresaker (eget kort nederst, bekreftelse med tittel og «Dette kan ikke angres», Avbryt endrer ingenting, melding «Oppgaven er slettet permanent.» på oversikten). Teksten sier at styresaken og boenheten ikke slettes.
- **Snarveier:** styresakens og boenhetens detaljside har en seksjon «Oppgaver» (nummer, tittel, status, frist) med knappen «Registrer oppgave» som åpner registreringen med styresaken (`?styresak=`) eller boenheten (`?boenhet=`) forhåndsvalgt. Boenhetens knapp vises bare for aktive boenheter, men eksisterende oppgaver på en inaktiv boenhet vises fortsatt. Verdiene i URL-en kontrolleres mot de faktiske dataene (ugyldig, ukjent eller inaktiv verdi gir en melding og ingen forhåndsvalg).

## Oversikt (M4, redesignet i M5D-R1)
Forsiden (`/`) heter «Oversikt» og svarer på ett spørsmål: hva må styret følge opp nå? Rekkefølgen er bevisst:
- **Beskjeder:** resultatet av en gjenoppretting (`RestoreResultNotice`) og feil står øverst og er aldri skjult i en meny. Kan data ikke leses, vises en feilmelding med «Prøv igjen» og ingen tall.
- **«+ Ny»:** hovedhandlingen øverst til høyre (`MoreMenu` med knappestil), med lenker til «Ny oppgave», «Ny styresak» og «Ny boenhet».
- **Tre tall (lenker):** «Forfalte oppgaver» (`/oppgaver?forfalt=1`, rød kant bare når tallet er over 0), «Åpne oppgaver» (`/oppgaver`) og «Åpne styresaker» (`/styresaker`). Definisjonene er de samme som i oppgavelisten og styresaklisten (`DashboardOverview`). Antall boenheter vises ikke lenger her.
- **Må følges opp:** inntil 5 oppgaver fra `DashboardOverview.FollowUpTasks` (forfalte først, så frist i dag, så frister de neste 7 dagene). Hver rad viser tittel (lenke), ansvarlig («Ikke tildelt» hvis ingen), frist og «Forfalt»/«Frist i dag». Er det flere enn 5, står «Viser 5 av n oppgaver som haster». Andre åpne oppgaver fylles ikke inn, slik at lista bare viser det som haster. «Se alle oppgaver» åpner hele listen.
- **Kommende saker med møtedato:** inntil 5 åpne (ikke avsluttede) styresaker med møtedato i dag eller senere, nærmeste dato først, med dato, tittel (lenke) og status. En kort forklaring sier at datoen er møtedatoen som er registrert på saken, og at den ikke betyr at et møte er bekreftet eller innkalt. Seksjonen heter bevisst ikke «Neste styremøte»: datoene kommer fra styresakene, ikke fra møtene under «Møter».
- **Elbillading:** en kort statuslinje (siste avstemming med differanse, eller siste avlesning av hovedmåleren hvis det ikke finnes avstemming) og lenkene «Elbillading» og «Registrer avlesning». Beregningene er uendret.
- **Førstegangsbruk:** er det ikke registrert noen boenheter, styresaker eller oppgaver, vises «Kom i gang» i stedet for nuller: boenhetene, styresaker (med forklaring) og oppgaver, med lenker, og en lenke til sikkerhetskopi. Så snart noe er registrert, forsvinner veiledningen, og tomme seksjoner forklarer hva man gjør.
- **Fjernet fra forsiden:** tallkortet «Aktive boenheter», «Aktuelle styresaker» (erstattet av «Kommende saker med møtedato»), «Kommende datoer», «Hurtighandlinger» (erstattet av «+ Ny») og knappen «Oppdater oversikten» (siden hentes på nytt hver gang den åpnes).
- **Smal skjerm:** alt ligger i én kolonne; oppgaver vises som lister (tittel, så ansvarlig, frist og forfallsmerke), uten vannrett rulling. Menyvalget i sidemenyen heter også «Oversikt».

## Elbillading (M4E-C)
- **Oversikt (R5):** faner «Oversikt · Registrer avlesning · Avstemming · Anlegg» (de eksisterende rutene `/elbillading`, `/elbillading/avlesning` og `/elbillading/avstemming`, som lenker med `aria-current`) øverst på de tre sidene. Under står «Status for ladeanlegget» som korte linjer i stedet for tallkort: hovedmålerens målerstand med dato og «Avlesningshistorikk», siste avstemming (fullstendig/ufullstendig, periode og differanse i kWh og prosent, eller at den ikke er beregnet) med «Se avstemmingen», og antall ladere per status. «Feil avlesning? Se historikk og rett» fører til hovedmålerens historikk, der «Korriger» og «Slett» finnes. Under står «Ladere og undermålere» gruppert etter sikringsskap (slik datagrunnlaget allerede sier; ladere uten undermåler kommer sist) med lenke til laderen, «Avlesningshistorikk» for undermåleren og siste målerstand. «Registrer lader» er en rolig knapp i sidetoppen. «Boenheter uten lader» er beholdt.
- **Samlet avlesning:** ett skjema med tidspunkt, hovedmåler og undermålerne gruppert etter sikringsskap (bare skap som har undermålere vises). Ved hvert felt står forrige målerstand og forbruket siden forrige. Tomt felt betyr «ikke avlest» og lagres ikke; 0 er en ekte verdi. Alt lagres i én transaksjon, og feil vises ved riktig felt uten at noe lagres. Etter lagring vises en bekreftelse med forbruk per måler og eventuelle målere som ikke ble avlest. **Ord (R5):** *målerstand* er tallet måleren viser (totalt kWh), *forbruk* er forskjellen mellom to målerstander; sidene bruker ordene konsekvent («Forrige målerstand», «Forbruk siden forrige avlesning», «Forbruk i perioden»), og en kort forklaring står øverst.
- **Norsk tid:** brukeren skriver norsk lokal tid (`datetime-local`). Tiden lagres som UTC. Klokkeslettet som ikke fantes (vår) avvises med forklaring, og klokkeslettet som forekommer to ganger (høst) krever at brukeren velger sommer- eller vintertid.
- **Avstemming:** perioden velges blant eksisterende avlesninger av hovedmåleren (ingen fri datovelger). Siden viser start og slutt, hovedmålerens forbruk, summen av undermålerne, differanse i kWh og prosent og en tabell per måler med de faktiske avlesningstidene. Fullstendig krever hovedmåler og alle oppgitte undermålere med dokumentert forbruk. Siden viser forventet, avlest og manglende undermålere hver for seg, oppgitt antall, og en melding når antallet ikke er kontrollert ved anlegget. Ellers står det hva som mangler og hva som må gjøres, og differansen vises ikke. Toleransen på 24 timer er forklart, og tilnærmede avlesninger er merket. **Forklaring (R5):** sammendraget viser «Forbruk i perioden målt av hovedmåleren», «Sum av forbruk i perioden på undermålerne» og «Differanse (hovedmåler − undermålere)» med prosent av hovedmålerens forbruk. En forklaring sier hva tallene betyr, hva en positiv, negativ eller null-differanse betyr, og at en differanse ikke i seg selv er et tap eller bevis på feil. Er grunnlaget ufullstendig, står det hva som mangler, differansen vises som «Ikke beregnet», og ingen retning forklares. Beregninger og avrunding er uendret.
- **Historikk, korrigering og sletting:** per måler, nyeste først, med forbruk siden forrige. Korrigering må passe mellom nabo-avlesningene og krever begrunnelse. Sletting krever begrunnelse og bekreftelse (`role="alertdialog"`). Under tabellen ligger «Endringshistorikk» (lukket til å begynne med) med begrunnelsene, verdiene fra før og «Gjenopprett» for slettede avlesninger.
- **Boenhet og dashboard:** boenhetssiden har en kompakt seksjon «Elbillader», og oversikten en kort statuslinje med siste avstemming og lenker til «Elbillading» og «Registrer avlesning».
- **Smal skjerm:** verifisert i nettleser på 375 px: ingen vannrett rulling på noen elbillingside.

## Fysiske målere og målerbytte (M2b)
- **Seksjonen «Fysisk måler»** står på laderens side og i målerens historikk: status (I drift, Tatt ut, Annullert), serienummer og «Tatt i bruk» (eller «Ukjent»), måler-ID, de andre målerne som har stått på plassen (med lenke til historikken), byttene med begrunnelse og eventuelle koblinger til andre kilder (bare visning). Mangler en slutt- eller startavlesning, står det en gul melding med felt for å registrere den.
- **«Bytt måler»** (`/elbillading/maler/{id}/bytt`): tidspunkt, sluttavlesning på gammel måler eller avkryssing for «ikke avlest», serienummer og startavlesning på ny måler eller tilsvarende avkryssing, og begrunnelse. Manglende verdi gir en forklaring om at forbruket over byttet blir ufullstendig. Feil vises ved riktig felt, og ingenting lagres. Etter lagring vises den nye måleren.
- **Tidligere målere** merkes «– tidligere måler, tatt ut …» der navnet vises.
- **Samlet avlesning** viser de målerne som var i drift på det valgte tidspunktet. Verdier i felt som forsvinner når tidspunktet endres, fjernes med beskjed.
- **Avstemming:** er en måler byttet i perioden, viser raden forbruket for hver måler for seg.
- **Annullering** av et feil bytte ligger lukket under seksjonen og krever begrunnelse. Teksten sier at bare avlesningene som ble registrert sammen med byttet, slettes. Er annullering ikke mulig, står det hvorfor, og hva brukeren eventuelt må slette selv.

## Skjemaer (M5D-R4)
Registrering og redigering av boenheter, styresaker og oppgaver følger samme mønster: det viktigste først, resten under «Flere valg» (`Disclosure`), ett lagringsvalg og «Avbryt». Obligatoriske felt er merket med «*», og øverst står «Felt merket med * må fylles ut». Sidene heter «Ny oppgave», «Ny styresak» og «Ny boenhet» (knappene i listene og på Oversikt heter det samme).

- **Oppgave:** først tittel (obligatorisk), ansvarlig, frist og «Gjelder». Under «Flere valg»: beskrivelse, kategori, prioritet, merknader og styresak. Direkte fra «Oppgaver» står en kort forklaring: «En oppgave er noe som skal gjøres. Hvis styret først må behandle eller vedta noe, kan du registrere en styresak.» Ingen styresak kreves for vanlige gjøremål.
- **Oppgave fra en styresak** (`?styresak=`): øverst står en ramme som sier hvilken styresak oppgaven knyttes til og hva saken gjelder. Styresakens boenhet er foreslått under «Gjelder» (bare hvis den er aktiv; ellers sier rammen at den ikke er foreslått). Boenheten kan endres til en annen eller til «Hele sameiet», og koblingen til styresaken står synlig utenfor «Flere valg» med valget «Ingen styresak». Forslaget er forhåndsutfylling, ikke en kobling som kreves. En boenhet i adressen (`?boenhet=`) har forrang over styresakens. Styresaken står også synlig utenfor «Flere valg» når en eksisterende oppgave er knyttet til en.
- **Styresak:** først tittel (obligatorisk), beskrivelse, «Registrert møtedato» og «Gjelder»; under «Flere valg»: prioritet og merknader. Beskrivelsen er synlig fordi den er det naturlige å skrive først. Møtedatoen forklares som «bare en registrert dato, ikke en innkalling til møte». Øverst står: «En styresak er noe styret skal behandle eller avgjøre …», med lenke til ny oppgave.
- **Boenhet:** først adresse (obligatorisk) og eier 1 med navn, telefon og e-post (valgfritt, med «+ Legg til eier 2»); under «Flere valg»: bolignummer, seksjonsnummer, boligtype, areal og merknader.
- **«Gjelder»** (`ScopeField`) erstatter «Tilknyttet boenhet»: valget «Hele sameiet» eller «En boenhet», og et felt «Boenhet» vises når «En boenhet» er valgt. Lagringsmodellen er uendret (`HousingUnitId = null` for hele sameiet). Velges «En boenhet» uten at en boenhet er valgt, står «Velg en boenhet, eller velg «Hele sameiet»» ved feltet, og ingenting lagres. Bytter man til «Hele sameiet» og tilbake, huskes boenheten.
- **«Flere valg»:** en kort oppsummering sier hva som ligger der. Den åpner seg automatisk når et felt der har en feil (både skjemafeil og feil fra domenet), og forblir åpen. Feilen står ved riktig felt, og alt som er skrevet beholdes. Ved redigering åpnes den fra start hvis den inneholder registrerte verdier, så ingenting skjules. Åpning og lukking endrer ingen feltverdier.

## Sikkerhetskopi (M5C)
Én side med to atskilte kort: «Lag sikkerhetskopi» og «Gjenopprett fra sikkerhetskopi». Fra R7 er gjenoppretting en sammenleggbar seksjon (`Disclosure`) som er **lukket som standard**, med en sammendragslinje som sier at den erstatter alle dataene og krever omstart. Den åpner seg selv når filen avvises (feil) eller en fil er kontrollert og venter på bekreftelse. En **ventende gjenoppretting** vises alltid øverst på siden, over begge kortene (med «Lukk SameieHub, start på nytt» og «Avbryt gjenopprettingen»), og da vises ikke filvalget. Advarselen om at filen ikke er kryptert står åpent i kortet «Lag sikkerhetskopi». Bekreftelsesboksen og motorenes kontroller er uendret. Ingen tekniske begreper (ingen migreringer, sjekksummer eller SQLite). Knappene deaktiveres mens en handling pågår. Filvalg (`InputFile`) viser en kontroll med forskjell på «nå» og «i sikkerhetskopien», en bekreftelsesboks (`role="alertdialog"`) og en forklaring på hva brukeren må gjøre ved omstart. Resultatet vises som en beskjed på forsiden og på siden. Interne banenavn vises aldri. Se [ARCHITECTURE.md](ARCHITECTURE.md), «Sikkerhetskopi og gjenoppretting i brukergrensesnittet (M5C)».

Fra M8-5 står en klargjort gjenoppretting som en gul boks med «Gjenopprettingen er ennå ikke gjennomført». I Windows-modus har boksen knappen «Avslutt og start på nytt» ved siden av «Avbryt gjenopprettingen»; ellers står den gamle forklaringen («Lukk SameieHub …»). Bekreftelsene før gjenopprettingen forberedes er uendret.

## Møter

| Rute | Side |
|---|---|
| `/moter` | Liste med visningene Planlagte, Gjennomførte og Alle |
| `/moter/ny`, `/moter/{id}/rediger` | Skjema: tittel, type, dato, klokkeslett, sted |
| `/moter/{id}` | Agenda med referat og vedtak, deltakere, samlet referat, godkjente versjoner |

- Sidens hovedknapp følger statusen: Marker som gjennomført, Godkjenn referatet, Gjenåpne møtet (med bekreftelse) eller Sett til planlagt igjen.
- Et låst møte viser en forklaring, og redigeringsfeltene skjules. Sletting tilbys bare når den er tillatt.
- Agendapunkter flyttes med knappene Opp og Ned, ikke dra og slipp, så det virker med tastatur.
- Styresaksiden har seksjonen «Behandlet i møter».

## Ikke laget ennå
Endringshistorikk for styresaker.
