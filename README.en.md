[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# startrail-bms-viewer

A standalone bundle BMS viewer & exporter for **Sixtar Gate: STARTRAIL**.

## Features
- Song list: jackets on the left like the in-game list, with song title, artist and levels; search by title, artist or ID
- Parses `SXGTBIN_*` in `aa\StandaloneWindows64\*_assets_all_*.bundle` with `LyrebirdDecrypter` + `MikazukiParser`
- Extracts `<songID>_jacket` cover art (`16:9` rectangle) and `<songID>.bank` audio (FSB5 Vorbis `.ogg`)
- Generates `.bms` in the `#BMSEDITER_PROFILE startrail` format (channels `16` LL, `11` L, `12` R, `13` RR, `14` LT, `15` RT, `18` GATE, holds `02`/`03`, gate open/close `04`/`05`). These are the lanes the sxtg2 mod reads, so a chart loaded back lands on its original keys. Bar lines and effect markers are not notes and are not exported.

## Tips
- Pick the game folder with **폴더 찾기…** (Browse) or drop it onto the window.
- Shortcuts: `Ctrl+F` search, `Ctrl+E` extract to a folder, `Ctrl+S` export `.bms`, `F5` rescan

## BMS Output Rules
- Channels and keysound codes follow the `#BMSEDITER_PROFILE` format above.
- Audio offset: measure 0 starts `#TPO::VAL` ms into the audio, so `-TPO` is written. `#BMSEDITER_OFFSET <ms>` is written right below `#BMSEDITER_PROFILE` in `0.####` format and omitted when 0 (editor rule: chart time = audio time + ms/1000, limited to ±60000 ms).
- Collisions: events that land on the same channel and slot (768 per measure) are never overwritten. A hold end wins and the following hold start/note is moved 1/768 measure later; distinct times that round to the same slot go to neighboring slots in time order. Simultaneous notes are kept by moving one to a free slot 1/768 measure away. Only when the neighboring slots are also taken are they merged, and the status bar shows a "N notes overlapped and were merged" warning.
- BPM table: BPM values are rounded to the printed precision (3 decimals) and registered once in `#BPM01-FF`; beyond 255 distinct values the remaining changes cannot be written and a warning is shown.
- File names: Windows-invalid characters in bundle/asset names (`<>:"/\|?*`, control characters) become `_`, trailing dots/spaces are removed, reserved names (`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1-9`, `LPT1-9`) get a `_` prefix, and duplicates within one folder export become `name (2).bms`.

## Known Limitations
- In chained holds (end and next start at the same instant) the next start is written 1/768 measure late.
- Interpreting `#TPO` as ms from the start of the audio follows the parser model; sync against the real game audio is not yet verified.
- Gate holds are written as `04`/`05`; an unclosed gate start becomes a gate note `04`.

## Tech Stack
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## Build & Run
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet test StartrailBmsViewer.Tests\StartrailBmsViewer.Tests.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```

- Unit tests: 86 xUnit tests (`StartrailBmsViewer.Tests`)
- Single-file EXE packaging: `publish.bat` (`publish\StartrailBmsViewer.exe`, `win-x64`)
