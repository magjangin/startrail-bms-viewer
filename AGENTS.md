# startrail-bms-viewer (`AGENTS.md`)

**Sixtar Gate: STARTRAIL** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- `aa\StandaloneWindows64\*_assets_all_*.bundle`의 `SXGTBIN_*`을 `LyrebirdDecrypter` + `MikazukiParser`로 파싱하고, `<곡ID>_jacket` (`16:9` 직사각형)과 `<곡ID>.bank` (FSB5 Vorbis `.ogg`)를 추출한다.
- `#BMSEDITER_PROFILE startrail` (`11, 12, 13, 14, 15, 18` 채널, 홀드 `02`/`03`, 게이트 `04`/`05`) 규격으로 `.bms`를 생성한다.

```powershell
dotnet build "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.csproj" -c Release
dotnet run --project "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.csproj" -c Release
```
