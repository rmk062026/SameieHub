# Mine bidrag til SameieHub

## Om dokumentet

Her beskriver jeg hva jeg har gjort i planleggingen, utviklingen og kvalitetssikringen av SameieHub, et administrasjonsprogram for små norske sameier. Status gjelder 1. desember 2026.

Jeg har vært prosjektets kravstiller, beslutningstaker og arkitekturansvarlige. Tekniske valg har jeg tatt med råd og støtte fra AI, og AI har stått for det meste av implementeringen.

**Claude Code har skrevet det meste av C#-koden. Mitt eget kodearbeid er `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs`** (commit `73240b1`), som jeg arbeidet med i Visual Studio med kodeeksempler og veiledning fra ChatGPT.

Jeg skiller tydelig mellom disse to, fordi AI-generert kode ikke skal fremstå som noe jeg har skrevet selv.

---

## 1. Bakgrunnen for SameieHub

SameieHub er en del av C#/.NET-opplæringen min hos Kodehode. Jeg ville lage noe realistisk i stedet for en liten øvingsoppgave, og noe jeg kan bygge videre på etterpå.

Utgangspunktet er et lite sameie med fire tomannsboliger og åtte selvstendige boenheter. Et slikt sameie trenger oversikt over boliger, eiere, styresaker, møter, vedtak, vedlikehold og elbillading.

Prosjektet lar meg arbeide med objektorientert C#, arkitektur, relasjonsdatabaser, brukergrensesnitt, validering, testing, Git og AI-assistert utvikling, og med hvordan delene henger sammen.

## 2. Min rolle

- **Kravstiller:** jeg har beskrevet behovene, hva programmet skal gjøre, og hvordan det skal fungere i praksis.
- **Beslutningstaker:** jeg har prioritert, avgrenset, godkjent milepæler og fletting, og sagt nei til det som ikke skulle med ennå.
- **Arkitekturansvarlig:** jeg har vurdert og godkjent løsningene, etter forslag og forklaringer fra ChatGPT og Claude Code. Jeg har ikke funnet opp arkitekturmønstrene selv.
- **Kvalitet:** jeg har satt reglene for arbeidet, krevd bygg, tester og CI, prøvd programmet og bedt om rettelser.

## 3. Arkitekturen

Jeg ønsket en løsning som var forståelig og mulig å videreutvikle. Vi valgte C#, .NET 10, Blazor Interactive Server, Entity Framework Core og SQLite, delt i fire prosjekter:

| Prosjekt | Ansvar |
|---|---|
| `SameieHub.Domain` | entiteter, forretningsregler, tjenester og repository-kontrakter |
| `SameieHub.Infrastructure` | lagring i SQLite med EF Core, migreringer og sikkerhetskopi |
| `SameieHub.Web` | brukergrensesnittet i Blazor og oppstarten |
| `SameieHub.Tests` | automatiske tester |

Begrunnelsen er å holde ansvarsområdene adskilt. Reglene skal gjelde uansett hvor i programmet en handling utføres, og de skal kunne testes uten nettleser eller database. En endring ett sted skal i minst mulig grad påvirke resten.

Møtestatusene er et konkret eksempel. Reglene jeg arbeidet med, ligger samlet i `MeetingStatusRules` i domenet, og `Meeting` bruker dem for alle endringer. Det holder derfor ikke å skjule en knapp: et godkjent møte er låst også i selve koden.

Se [ARCHITECTURE_EXPLAINED.md](ARCHITECTURE_EXPLAINED.md) for en teknisk gjennomgang.

## 4. Teknologivalg

**C# og .NET 10.** Jeg ville bruke det jeg lærer hos Kodehode i et større, sammenhengende program.

**Blazor i stedet for et tradisjonelt Windows-program.** Vi vurderte begge. Blazor gir et responsivt grensesnitt i én lokal applikasjon uten separat API. Ulempen er at programmet starter en lokal webserver og vises i nettleseren. Da jeg prøvde demoen, opplevde jeg oppstarten gjennom PowerShell som tungvint, og ba om oppstart med dobbeltklikk. Demoen har nå en egen startfil, og Windows-versjonen har installasjonsprogram og vanlig snarvei.

**SQLite og EF Core.** Programmet brukes lokalt og trenger ingen databaseserver, men jeg ville fortsatt ha relasjoner, fremmednøkler og SQL. Lagringen er en sentral del av backend-utvikling, ikke bare noe brukergrensesnittet forholder seg til.

**Lokal applikasjon for én bruker.** Det begrenser kompleksiteten. Flere brukere, deling mellom enheter og ekstern tilgang må tas senere.

**xUnit, bUnit, integrasjonstester og GitHub Actions.** Jeg har prioritert at hver milepæl skal levere testbar funksjonalitet, ikke bare kode som kompilerer.

Flere detaljer står i [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md).

## 5. Funksjonene jeg har bestilt og formet

**Boenheter.** Separate boenheter i tomannsboliger med adresse, seksjonsnummer, areal og type, opptil to eiere med kontaktopplysninger, merknader, og aktiv eller inaktiv. En boenhet skal kunne bli inaktiv uten at historikken forsvinner.

**Styresaker.** Saker med status, prioritet, beskrivelse, vedtak og vedtaksdato, eventuelt knyttet til en boenhet.

**Oppgaver og vedlikehold.** Ansvarlig, prioritet, frist, status, fullføring og gjenåpning, og kobling til boenhet og styresak. Slik går veien fra en sak styret har diskutert, til et arbeid som skal utføres.

**Oversikt.** En startside som raskt viser forfalte og åpne oppgaver, åpne styresaker, kommende saker og status for elbillading.

**Elbillading, møter, sikkerhetskopi og Windows-versjon** er beskrevet under.

**Personvern.** Eiernavn og kontaktopplysninger skal bare ligge i den lokale databasen, aldri i logger, tester, demodata eller commits.

## 6. Elbillading: kunnskap om anlegget formet datamodellen

Dette er det tydeligste eksemplet på at mine innspill har endret prosjektet.

I den første demoen sto laderne bare som merknader på boenhetene. Da jeg prøvde programmet, ga det ikke god nok oversikt, og jeg ønsket en egen modul der man kan se om en lader er i bruk, registrere strømforbruk manuelt og se historikk.

Deretter beskrev jeg hvordan anlegget faktisk er bygget: åtte carporter med hver sin lader, én felles hovedmåler, to sikringsskap og fire separate undermålere i hvert skap. Undermålerne er egne fysiske målere, ikke innebygd i ladeboksene.

Det gjorde modulen større enn først planlagt. Programmet må skille mellom akkumulerte målerstander og forbruk i en periode, sammenligne summen av undermålerne med hovedmåleren, og håndtere manglende avlesninger og ulike tidspunkt.

Modulen er ferdig: database, brukergrensesnitt, registrering, historikk med korrigering, avstemming og demodata. Jeg har bidratt med behovene og kunnskapen om anlegget. Claude Code har implementert modellen og beregningene.

## 7. Møteadministrasjonen: krav og eget kodearbeid

Jeg stilte kravene: styremøter og årsmøter, agenda, deltakere med fremmøte og stemmerett, referat, flere forslag og vedtak, statusene Planlagt, Gjennomført, Godkjent og Avlyst, kontrollert gjenåpning med bevarte referatversjoner, oppfølgingsoppgaver, og at eksisterende data skulle beholdes. Claude foreslo standardvalg for detaljene, se [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md).

Jeg reserverte en avgrenset del til meg selv: reglene for statusoverganger, vernet mot å redigere godkjente og avlyste møter, og testene for dette. Resultatet er `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs` med 44 testtilfeller, blant annet alle 16 kombinasjoner av fra- og til-status. Jeg skrev koden i Visual Studio med kodeeksempler og veiledning fra ChatGPT.

På grunn av innleveringsfristen godkjente jeg at Claude Code implementerte resten av modulen, med mine regler brukt direkte og uten at filene mine ble endret.

Modulen er ferdig på grenen `feature/meeting-management`. Den er ikke flettet til `main` ennå.

## 8. Slik organiserte jeg utviklingen

Jeg har arbeidet i avgrensede milepæler, slik at hver del kunne testes og vurderes før neste.

| Milepæl | Innhold | Status |
|---|---|---|
| M0 | Prosjektgrunnlag, arkitektur og CI | Ferdig |
| M1 | Boenheter og eiere | Ferdig |
| M2 | Styresaker og vedtak | Ferdig |
| M3 | Oppgaver og vedlikehold | Ferdig |
| M4 | Oversikt (dashboard) | Ferdig |
| M4D | Fiktiv og isolert demodatabase | Ferdig |
| M4E | Elbillading i flere faser | Ferdig |
| M5A–M5C | Sikkerhetskopi og gjenoppretting | Ferdig |
| M5D | Forenkling og redesign av brukergrensesnittet | Ferdig |
| M8 | Windows-versjon, tilgangsvern og installasjonsprogram | Ferdig, ikke utgitt |
| MM | Møteadministrasjon | Ferdig på egen gren |

Det faste mønsteret har vært:

1. Diskutere behov og alternativer.
2. Bestemme innhold og avgrensninger.
3. La Claude Code implementere den avtalte delen.
4. Gå gjennom rapporten med tester og endringer, noen ganger med ekstra kodekontroll i ChatGPT.
5. Be om rettelser der det trengs.
6. Godkjenne neste steg.

## 9. Hvordan jeg har brukt ChatGPT og Claude Code

**ChatGPT** har vært sparringspartner og veileder: idéer, teknologistakk og arkitektur, krav, prioriteringer, oppgaver til Claude Code, gjennomgang av rapporter, utvalgte kildefiler og GitHub Actions, og kodeeksempler til statusreglene.

**Claude Code** har vært implementeringsagent: C#-klasser, tjenester, repositories, migreringer, Blazor-komponenter, de fleste testene, nettleserkontroller, dokumentasjon, commits og push.

Det er jeg som avgjør hvilke problemer vi skal løse, og om et forslag skal gjennomføres. Det krever at jeg forstår kravene og de sentrale valgene godt nok til å vurdere dem.

## 10. Kvalitetssikring og testing

### Automatiske tester

Ved den siste sluttkontrollen på møtegrenen bestod **1847 automatiske tester**, og **93 av 93 kontroller av Windows-pakken**. Testene dekker domeneregler, lagring mot SQLite, brukergrensesnitt, oppstart og arkitektur, og GitHub Actions kjører dem ved endringer.

Claude Code har skrevet de fleste testene og kjørt sluttkontrollen. Mine egne tester er de 44 testtilfellene for møtestatusene.

### Krav til kontroll

Jeg har krevd at det skilles mellom hva som er testet automatisk, prøvd for hånd og ikke testet. Tester og demo skal bruke isolerte databaser med fiktive data, ikke den ordinære databasen. Ingenting flettes eller utgis uten at jeg har godkjent det.

### Ekstra kodegjennomgang

Etter M4D lot jeg ChatGPT gå gjennom demodatabasen. Den fant svakheter i kontrollen av databasebanen og av om demodataene var komplette. Jeg prioriterte rettelsene før vi gikk videre, og Claude Code implementerte dem med tester. Slik stolte jeg ikke bare på implementeringsagentens egen rapport.

### Egen utprøving

Jeg har startet demoen på min egen PC. Der oppdaget jeg at ladeinformasjonen ga dårlig oversikt, og at oppstarten var tungvint. I møtedelen har jeg prøvd å opprette et møte og agendapunkter, endre en agendatittel og flytte punkter. Jeg har også selv testet sikkerhetskopiering og gjenoppretting i en vanlig nettleser, og det fungerte.

### Ikke kontrollert ennå

Windows-versjonen er ikke prøvd på en ren maskin eller av andre brukere, installasjonsfilen er ikke signert, og databasen er ikke kryptert.

## 11. Eksempler på hvordan mine valg har påvirket løsningen

| Mitt valg eller innspill | Resultat |
|---|---|
| Et sameie kan ha to eiere per boenhet | Boenhetsmodellen støtter to eiere med egne kontaktopplysninger |
| Modulene skal henge sammen | Man ser oppgavene til en styresak eller boenhet, og møtene til en styresak |
| Jeg ville se programmet med realistiske data | Et fiktivt sameie med åtte boenheter, tolv styresaker, tjue oppgaver og ladeanlegg, atskilt fra den ordinære databasen |
| Svakheter i demo-seedingen skulle rettes først | Strengere kontroller før videre utvikling |
| Laderne trengte en egen modul | Egen modul med hovedmåler, undermålere og avstemming |
| Data skal kunne reddes | Sikkerhetskopi og gjenoppretting ble et krav før versjon 1.0 |
| Programmet skal kunne brukes uten utviklerverktøy | Selvstendig Windows-versjon med installasjonsprogram |
| Godkjente referater skal ikke endres i det stille | Låsing, kontrollert gjenåpning og bevarte referatversjoner |
| Sesjonsvernet skulle prioriteres i sluttkontrollen | En åpen side kan ikke lenger endre data etter at sesjonen er utløpt |

Prosjektet var ikke ferdig bestemt fra starten. Flere krav kom etter diskusjoner og praktisk bruk.

## 12. Hva jeg arbeider med å lære

Jeg ønsker mer enn å få en AI-agent til å produsere kode. Jeg arbeider med å kunne forklare:

- Forskjellen mellom en klasse og et interface, og hvordan objekter og properties brukes.
- Hvorfor `private set` kan beskytte domenemodeller.
- Hvordan `async` og `await` fungerer.
- Hvordan Dependency Injection kobler sammen tjenester, og hvorfor vi bruker repositories.
- Hvordan EF Core mapper objekter til SQLite, og hvordan fremmednøkler beskytter relasjoner.
- Hvorfor en databasekontekst bør ha riktig levetid.
- Validering, feilhåndtering, enhetstester og integrasjonstester.
- Hvordan UTC og norsk kalenderdato håndteres.

Målet er å kunne følge en funksjon fra brukergrensesnittet, gjennom reglene til databasen, og begrunne hvorfor vi valgte den løsningen.

**Dette er læringsmål, ikke en påstand om at jeg behersker alt fullt ut.**

## 13. Mitt syn på AI-assistert utvikling

AI kan bidra med kode, tester, dokumentasjon og feilsøking, men resultatet avhenger av tydelige krav, gode beslutninger og kvalitetssikring. Derfor mener jeg det er relevant å lære både programmering og hvordan AI brukes i en profesjonell utviklingsprosess.

AI erstatter ikke behovet for å forstå koden. Når en AI-agent gjør en feil, må noen kunne oppdage den, forstå konsekvensen og vurdere rettingen.

## 14. Hva jeg ville gjort annerledes

- Satt av mer tid underveis til å sette meg inn i koden. Det går raskt å få ny funksjonalitet, men forståelsen må bygges i eget tempo.
- Skrevet en del av koden selv tidligere, slik jeg gjorde med møtestatusene.
- Prøvd programmet for hånd oftere, ikke bare etter flere milepæler.
- Vurdert brukervennlighet tidlig. Oppstarten av demoen viste at noe kan virke teknisk uten å være enkelt for en vanlig bruker.

## 15. Videreutvikling

Ingenting av dette er laget ennå:

- Velge møtedeltakere fra registrerte seksjoner, med seksjonsnummer og eventuelt representantens navn.
- Møter på oversikten og utskrift av referat.
- Strømavregning og import av fakturaer.
- Synkronisering med appen Ladeavlesning.
- Prøvedrift hos Rinddalen Sameie fra januar 2027.
- Brukersystem, nettside eller PWA og én sentral datakilde.
- På sikt flere sameier.

Før en prøvedrift med virkelige personopplysninger må blant annet test på ren maskin, kryptering, signering og ansvaret for opplysningene avklares. Se [ROADMAP.md](ROADMAP.md).

## 16. Oppsummering

SameieHub er et AI-assistert utviklingsprosjekt der jeg har vært kravstiller, beslutningstaker og arkitekturansvarlig. Mine viktigste bidrag er:

1. Produktidéen, behovene og kravene.
2. Kunnskapen om hvordan et lite sameie og ladeanlegget faktisk fungerer.
3. Prioriteringer, avgrensninger og designbeslutninger.
4. Vurdering og godkjenning av arkitektur og teknologivalg, med AI-støtte.
5. Styring av milepæler, GitHub og kvalitetskontroll.
6. Egen utprøving og tilbakemeldinger.
7. Eget kodearbeid i `MeetingStatusRules.cs` og `MeetingStatusRulesTests.cs` (commit `73240b1`), med kodeeksempler og veiledning fra ChatGPT.

Claude Code har skrevet resten av implementasjonen. For meg er SameieHub både et program som kan brukes videre, og en læringsprosess i C#, arkitektur og AI-assistert utvikling.

## 17. Videre lesing

- [PROJECT_OWNERSHIP_AND_AI.md](PROJECT_OWNERSHIP_AND_AI.md): den korte versjonen av min rolle.
- [ARCHITECTURE_EXPLAINED.md](ARCHITECTURE_EXPLAINED.md) og [PROJECT_STRUCTURE.md](PROJECT_STRUCTURE.md): hvordan programmet er bygget opp.
- [CODE_WALKTHROUGH.md](CODE_WALKTHROUGH.md): sentral C#-kode.
- [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md): valg og alternativer.
- [REQUIREMENTS.md](REQUIREMENTS.md) og [MEETING_REQUIREMENTS.md](MEETING_REQUIREMENTS.md): krav.
- [TESTING.md](TESTING.md): teststrategi og sluttkontroll.
- [PRESENTATION_GUIDE.md](PRESENTATION_GUIDE.md) og [DEMO.md](DEMO.md): presentasjon og demo.
