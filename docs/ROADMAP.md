# Videreutvikling

Veikart etter Kodehode-innleveringen (`v1.0.0-kodehode`). Ingenting av dette er implementert. Detaljer, datamodell, akseptansekriterier og åpne beslutninger står i [V2_PLAN.md](V2_PLAN.md), som er et **forslag til godkjenning**.

## SameieHub 2.0, i foreslått rekkefølge

| Trinn | Hva |
|---|---|
| V2-0 | Egen utviklingsdatabase, versjonering og oppgraderingstest fra versjon 1 |
| I0 | Undersøke mobilappen Ladeavlesning (ingen endringer) |
| V2-1 | Sporbar historikk for korrigerte og slettede avlesninger |
| V2-P | Pilotklargjøring: personvern, kryptering, sikkerhetskopier, ren maskin |
| V2-2 | Stabile ID-er for målere og lagrede avlesningsrunder |
| V2-4 til V2-6 | Strømfakturaer, avregning per lader, avslutning og revisjon |
| V2-3 | Målerbytte (flyttes fram ved behov) |
| I1 | Filimport fra Ladeavlesning |
| I2 | Sikker synkronisering over internett (egen plan først) |

**Pilot:** prøvedrift hos Rinddalen Sameie er ønsket fra januar 2027. Ekte data bør ikke registreres før V2-0, V2-1 og V2-P er godkjent.

## Senere

| Område | Hva |
|---|---|
| Møter | Velge møtedeltakere fra registrerte seksjoner, med seksjonsnummeret som hovedidentifikasjon og representantens navn ved behov |
| Møter | Møter på oversikten, utskrift eller PDF av referat |
| Plattform | Nettside eller PWA med brukere og roller for styremedlemmer og seksjonseiere, og én sentral database |
| Flere sameier | Adskilte sameier, administrasjonsløsning for leverandøren og eventuell kommersiell distribusjon |

Ikke planlagt: utsendelse av faktura og bankintegrasjon.
