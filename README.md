# CD Studio

Tein tän ohjelman, koska halusin tehdä omille poltetuille levyille kunnon kannet ja tarrat ilman että pitää säätää viidellä eri ohjelmalla. Tällä onnistuu A4-kannet, levyn päälle tulostus ja itse CD:n polttaminen. Kaikki on yhdessä exessä.

*Small Windows app I made for CD covers, disc labels and burning audio CDs. English and Finnish.*

## Mitä sillä voi tehdä

- A4-kannet: etukansi, takakansi ja selkämykset. Biisilistan voi liittää suoraan soittolistasta.
- Levytarrat: omat kuvat, kaarevat tekstit ja valmiita pohjia. Fontteja on mukana reilu 50.
- Tulostus suoraan levylle, jos tulostimessa on CD-taso (itellä Epson XP-760).
- Audio-CD:n poltto FLAC-, MP3- ja WAV-tiedostoista. Biisit siirtyy samalla takakanteen.

## Käyttö

Lataa `CD Studio.exe` Releases-kohdasta ja aja se, asennusta ei tarvii.

Toimii Windows 10/11:llä (64-bit). Windows voi herjata tuntemattomasta ohjelmasta, koska exeä ei oo allekirjoitettu. Siitä pääsee ohi: *Lisätietoja → Suorita silti*.

Asetukset ja työt menee kansioon `%LOCALAPPDATA%\CD Studio`.

## Jos haluut buildata ite

Tarvitset .NET SDK:n ja .NET Framework 4.8 -kehityspaketin.

```powershell
dotnet build poltto -c Release -o poltto/out
dotnet build studio -c Release
```

Exe tulee kansioon `studio/bin/Release/net48/`.

## Kansiot

- `cd-kansi-a4.html` – koko käyttöliittymä
- `studio/` – Windows-puoli (ikkuna, tulostus, tiedostot)
- `poltto/` – polttoapuri
- `engine/CDBurnerXP/` – polttomoottori
- `fonts/` – fontit
- `build/` – kuvake

Fontit on Google Fontsista (SIL Open Font License).
