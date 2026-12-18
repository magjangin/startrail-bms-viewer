[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# startrail-bms-viewer

**Sixtar Gate: STARTRAIL** 전용 독립 번들 BMS 뷰어 & 추출기입니다.

## 주요 기능
- `aa\StandaloneWindows64\*_assets_all_*.bundle`의 `SXGTBIN_*`을 `LyrebirdDecrypter` + `MikazukiParser`로 파싱
- `<곡ID>_jacket` (`16:9` 직사각형) 커버 및 `<곡ID>.bank` (FSB5 Vorbis `.ogg`) 오디오 추출
- `#BMSEDITER_PROFILE startrail` (`11, 12, 13, 14, 15, 18` 채널, 홀드 `02`/`03`, 게이트 `04`/`05`) 규격으로 `.bms` 생성

## 기술 스택
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 빌드 및 실행
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```
