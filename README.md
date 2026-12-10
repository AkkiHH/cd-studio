# CD Studio

I made this because I wanted proper covers and labels for my own burned CDs without juggling five different programs. It does A4 covers, printing straight onto the disc and burning the CD itself. Everything's in one exe. English and Finnish.

## What it does

- A4 covers: front, back and spines. You can paste the tracklist straight from a playlist.
- Disc labels: your own images, curved text and ready-made templates. About 50 fonts included.
- Prints straight onto the disc if your printer has a CD tray (I use an Epson XP-760).
- Burns audio CDs from FLAC, MP3 and WAV. The tracks go onto the back cover at the same time.

## Using it

Grab `CD Studio.exe` from Releases and run it, no install needed.

Works on Windows 10/11 (64-bit). Windows might complain about an unknown app since the exe isn't signed. You can get past it with *More info → Run anyway*.

Settings and projects are saved to `%LOCALAPPDATA%\CD Studio`.

## Building it yourself

You need the .NET SDK and the .NET Framework 4.8 developer pack.

```powershell
dotnet build poltto -c Release -o poltto/out
dotnet build studio -c Release
```

The exe ends up in `studio/bin/Release/net48/`.

## Folders

- `cd-kansi-a4.html` – the whole UI
- `studio/` – the Windows side (window, printing, files)
- `poltto/` – burning helper
- `engine/CDBurnerXP/` – burning engine
- `fonts/` – fonts
- `build/` – icon

Fonts are from Google Fonts (SIL Open Font License).

---

## Suomeksi

Tein tän ohjelman, koska halusin tehdä omille poltetuille levyille kunnon kannet ja tarrat ilman että pitää säätää viidellä eri ohjelmalla. Tällä onnistuu A4-kannet, levyn päälle tulostus ja itse CD:n polttaminen. Kaikki on yhdessä exessä.

**Mitä sillä voi tehdä**

- A4-kannet: etukansi, takakansi ja selkämykset. Biisilistan voi liittää suoraan soittolistasta.
- Levytarrat: omat kuvat, kaarevat tekstit ja valmiita pohjia. Fontteja on mukana reilu 50.
- Tulostus suoraan levylle, jos tulostimessa on CD-taso (itellä Epson XP-760).
- Audio-CD:n poltto FLAC-, MP3- ja WAV-tiedostoista. Biisit siirtyy samalla takakanteen.

**Käyttö**

Lataa `CD Studio.exe` Releases-kohdasta ja aja se, asennusta ei tarvii.

Toimii Windows 10/11:llä (64-bit). Windows voi herjata tuntemattomasta ohjelmasta, koska exeä ei oo allekirjoitettu. Siitä pääsee ohi: *Lisätietoja → Suorita silti*.

Asetukset ja työt menee kansioon `%LOCALAPPDATA%\CD Studio`.

**Jos haluut buildata ite**

Tarvitset .NET SDK:n ja .NET Framework 4.8 -kehityspaketin, ja komennot on samat kuin yllä. Exe tulee kansioon `studio/bin/Release/net48/`.

Fontit on Google Fontsista (SIL Open Font License).
