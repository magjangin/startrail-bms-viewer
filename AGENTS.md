# startrail-bms-viewer (`AGENTS.md`)

**Sixtar Gate: STARTRAIL (Steam App ID `1802720`, Build `26945073`, LastUpdated `2026-11-27`, `AutoUpdateBehavior=0` 미고정)** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- `aa\StandaloneWindows64\*_assets_all_*.bundle`의 `SXGTBIN_*`을 `LyrebirdDecrypter` + `MikazukiParser`로 파싱하고, `<곡ID>_jacket` (`16:9` 직사각형)과 `<곡ID>.bank` (FSB5 Vorbis `.ogg`)를 추출한다.
- `#BMSEDITER_PROFILE startrail` (`16` LL, `11` L, `12` R, `13` RR, `14` LT, `15` RT, `18` GATE 채널, 홀드 `02`/`03`, 게이트 개폐 `04`/`05`) 규격으로 `.bms`를 생성한다.
- 리소스 경계 가드: `GameBundleScanner.MaxResourceBytes` (512MB), `IsValidResourceSlice`(AudioClip·텍스처 `m_StreamData`, `MatchesDirectoryEntry` 상대 경로 매칭 통일), `m_AudioData` 폴백 상한, `IsValidTextureSize`(BGRA8888 해상도 오버플로 차단), `.bank` 파일 크기 상한 및 `Trace` 오류 로깅.
- 메모리/비동기 최적화: 커버 BGRA 제자리 상하 반전(`FlipRowsInPlace` + `ArrayPool<byte>`), `OnChartSelected` 단일 `Task.Run` 통합, `OnClosed` 시 세대 번호 증가 및 `_exportBusy` 완료 후 비트맵 지연 해제.
- 번들 재사용: `LoadSongPreview`(커버+차트 목록 단일 번들 오픈) 및 `LoadCharts`(폴더째 추출 시 번들별 1회 오픈).
- 단일 파일 EXE 배포: `publish.bat` → `publish\StartrailBmsViewer.exe` (`win-x64`, Git 미추적).

```powershell
dotnet build "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.Tests\StartrailBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\startrail-bms-viewer\StartrailBmsViewer.csproj" -c Release
```
- 단위 테스트: xUnit 60개 (`StartrailBmsViewer.Tests`: `StartrailCoreTests`, `StartrailLaneTests`, `BmsExportRulesTests`, `ResourceGuardTests`).

## 레인 배정의 근거 (2026-12-22)

- 게임 `RhythmGame.LaneIndex`는 `LL=0, L=1, R=2, RR=3, LT=4, RT=5, GATE=6, OPEN=9`, sxtg2 `BmsParser.LaneMapping`은 `16→0, 11→1, 12→2, 13→3, 14→4, 15→5, 18→6`이다. 그래서 `16=LL, 11=L, 12=R, 13=RR, 14=LT, 15=RT, 18=GATE`. 같은 표가 STARTRAIL 모드 레포 `docs/02-systems/BMS_CONVERSION.md`에 기계어로 확인되어 있다.
- 채보의 레인은 `Lane_LL/L/R/RR/LT/RT`, `Lane_GATE`(또는 `Lane_Gate`), `GateMarker`(TAG `Gate Open`, 시작·끝 쌍), `Lane_BAR_LINE`(마디선), `Lane_EFFECT`·`Lane_EFFECT2`(연출)뿐이다(2247개 채보 전수 확인).
- `Lane_GATE`는 가운데 건반이라 `01`/`02`/`03`, `GateMarker`가 게이트 개폐라 `04`/`05`다. 둘을 "GATE가 들어간 이름"으로 묶지 않는다.
- **실패했던 방법:** 이름을 부분 일치(`Contains("_L")` 등)로 찾던 예전 코드는 마디선 약 5만 2천 개를 노트로, 가운데 건반 노트 약 18만 개를 게이트 열림으로 내보냈고, `L`과 `LT`가 한 채널에 겹쳤으며, 진짜 게이트 개폐는 빠졌다. 레인 이름은 통째로 비교하고, 모르는 이름은 짐작하지 않고 경고로 알린다.
- 게이트 `04`/`05`는 모드가 채널을 가리지 않으므로 그 순간 건반 노트가 없는 채널에 놓는다. 앞 게이트가 닫히는 순간 다음이 열리면 같은 채널에 두어 닫힘 → 열림 순서를 지킨다.
- 이 날짜보다 먼저 뽑은 `.bms`는 레인이 틀리므로 다시 뽑아야 한다.
- **전곡 비교(2026-12-22):** 닷넷판과 Rust판으로 게임의 모든 채보를 뽑아 노트 단위로 비교했다. 2247개 채보에서 레인별 노트 수가 원본과 모두 같다.
