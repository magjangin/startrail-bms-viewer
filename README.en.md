[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# startrail-bms-viewer

A standalone bundle BMS viewer & exporter for **Sixtar Gate: STARTRAIL**.

## Features
- Parses `SXGTBIN_*` in `aa\StandaloneWindows64\*_assets_all_*.bundle` with `LyrebirdDecrypter` + `MikazukiParser`
- Extracts `<songID>_jacket` cover art (`16:9` rectangle) and `<songID>.bank` audio (FSB5 Vorbis `.ogg`)
- Generates `.bms` in the `#BMSEDITER_PROFILE startrail` format (channels `11, 12, 13, 14, 15, 18`, holds `02`/`03`, gates `04`/`05`)

## Tech Stack
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## Build & Run
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```
