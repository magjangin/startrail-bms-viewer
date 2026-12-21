# startrail-bms-viewer (`AGENTS.md`)

**Sixtar Gate: STARTRAIL (Steam App ID `1802720`, Build `26945073`, LastUpdated `2026-11-27`, `AutoUpdateBehavior=0` 미고정)** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- `aa\StandaloneWindows64\*_assets_all_*.bundle`의 `SXGTBIN_*`을 `LyrebirdDecrypter` + `MikazukiParser`로 파싱하고, `<곡ID>_jacket` (`16:9` 직사각형)과 `<곡ID>.bank` (FSB5 Vorbis `.ogg`)를 추출한다.
- `#BMSEDITER_PROFILE startrail` (`11, 12, 13, 14, 15, 18` 채널, 홀드 `02`/`03`, 게이트 `04`/`05`) 규격으로 `.bms`를 생성한다.
- 리소스 경계 가드: `GameBundleScanner.MaxResourceBytes` (512MB), `IsValidResourceSlice`(AudioClip·텍스처 `m_StreamData`, `MatchesDirectoryEntry` 상대 경로 매칭 통일), `m_AudioData` 폴백 상한, `IsValidTextureSize`(BGRA8888 해상도 오버플로 차단), `.bank` 파일 크기 상한 및 `Trace` 오류 로깅.
- 메모리/비동기 최적화: 커버 BGRA 제자리 상하 반전(`FlipRowsInPlace` + `ArrayPool<byte>`), `OnChartSelected` 단일 `Task.Run` 통합, `OnClosed` 시 세대 번호 증가 및 `_exportBusy` 완료 후 비트맵 지연 해제.
- 번들 재사용: `LoadSongPreview`(커버+차트 목록 단일 번들 오픈) 및 `LoadCharts`(폴더째 추출 시 번들별 1회 오픈).
- 단일 파일 EXE 배포: `publish.bat` → `publish\StartrailBmsViewer.exe` (`win-x64`, Git 미추적).

```powershell
dotnet build "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.Tests\StartrailBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.csproj" -c Release
```
- 단위 테스트: xUnit 43개 (`StartrailBmsViewer.Tests`: `StartrailCoreTests`, `BmsExportRulesTests`, `ResourceGuardTests`).
