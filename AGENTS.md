# startrail-bms-viewer (`AGENTS.md`)

**Sixtar Gate: STARTRAIL (Steam App ID `1802720`, Build `26945073`, LastUpdated `2026-11-27`, `AutoUpdateBehavior=0` 미고정)** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.2` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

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
- 단위 테스트: xUnit 86개 (`StartrailBmsViewer.Tests`: `BmsEventGridPlacementTests`, `BmsExportRulesTests`, `JacketTests`, `MikazukiTimingTests`, `ResourceGuardTests`, `StartrailCoreTests`, `StartrailLaneTests`, `StartrailTitlesTests`).

## 레인 배정의 근거 (2026-12-22)

- 게임 `RhythmGame.LaneIndex`는 `LL=0, L=1, R=2, RR=3, LT=4, RT=5, GATE=6, OPEN=9`, sxtg2 `BmsParser.LaneMapping`은 `16→0, 11→1, 12→2, 13→3, 14→4, 15→5, 18→6`이다. 그래서 `16=LL, 11=L, 12=R, 13=RR, 14=LT, 15=RT, 18=GATE`. 같은 표가 STARTRAIL 모드 레포 `docs/02-systems/BMS_CONVERSION.md`에 기계어로 확인되어 있다.
- 채보의 레인은 `Lane_LL/L/R/RR/LT/RT`, `Lane_GATE`(또는 `Lane_Gate`), `GateMarker`(TAG `Gate Open`, 시작·끝 쌍), `Lane_BAR_LINE`(마디선), `Lane_EFFECT`·`Lane_EFFECT2`(연출)뿐이다(2247개 채보 전수 확인).
- `Lane_GATE`는 가운데 건반이라 `01`/`02`/`03`, `GateMarker`가 게이트 개폐라 `04`/`05`다. 둘을 "GATE가 들어간 이름"으로 묶지 않는다.
- **실패했던 방법:** 이름을 부분 일치(`Contains("_L")` 등)로 찾던 예전 코드는 마디선 약 5만 2천 개를 노트로, 가운데 건반 노트 약 18만 개를 게이트 열림으로 내보냈고, `L`과 `LT`가 한 채널에 겹쳤으며, 진짜 게이트 개폐는 빠졌다. 레인 이름은 통째로 비교하고, 모르는 이름은 짐작하지 않고 경고로 알린다.
- 게이트 `04`/`05`는 모드가 채널을 가리지 않으므로 그 순간 건반 노트가 없는 채널에 놓는다. 앞 게이트가 닫히는 순간 다음이 열리면 같은 채널에 두어 닫힘 → 열림 순서를 지킨다.
- 이 날짜보다 먼저 뽑은 `.bms`는 레인이 틀리므로 다시 뽑아야 한다.
- **전곡 비교(2026-12-22):** 닷넷판과 Rust판으로 게임의 모든 채보를 뽑아 노트 단위로 비교했다. 2247개 채보에서 레인별 노트 수가 원본과 모두 같다.

## 구간(#ARB)과 노트 시각 규칙 (2026-12-22 확인)

게임 기계어(`SixtarGate.MikazukiConverter.Parse`, `Sixtarithm.Pattern.GetBlockIndexByWeight`·`GetGlobalTimingByWeight`)로 확인했다.

- 노트의 전체 위치 = 구간 시작 위치(앞 구간 `LEN`의 합) + `VAL`. 시각은 노트가 **적힌 구간이 아니라** 그 전체 위치가 놓이는 구간의 BPM으로 계산한다. 노트를 전부 첫 구간에 몰아 적은 채보가 10개 있다(succubus 15_L 등).
- 위치 w가 놓이는 구간은 누적 끝 위치가 w보다 큰 첫 구간이다. `LEN:[0,1]` 구간은 시간이 흐르지 않는다(곡 끝에 붙은 채보가 704개, 4박으로 세면 안 된다).
- `sense` `SXGTBIN_17_L`과 `alicein` `SXGTBIN_16`은 `LEN`이 0과 음수로 깨져 있어 게임 규칙대로 해도 음악과 맞지 않는다. 같은 곡 다른 난이도의 `#ARB`를 빌리면 노트가 100% 겹치므로 그렇게 읽는다(`MikazukiParser.BorrowTempo`). **이 두 곡은 다시 뽑아야 한다.** 다른 채보는 곡 끝의 쓸모없는 BPM 줄만 사라지고 노트는 그대로다.
- STARGAZER 채보 168개에는 이런 경우가 없어 STARGAZER 뷰어는 고치지 않았다.
- Rust판 `startrail-bms-viewer-rs`와 전 채보 출력이 같아야 한다(2,247개 중 2,245개 동일, 나머지 둘은 칸 반올림 2ms 이내).

## 노트를 놓는 격자 (2026-12-23)

- 노트와 BPM 변경은 한 마디 **768분할**에 반올림해 놓고, 줄 길이는 최대공약수로 줄인다(`Services/BmsEventGrid.cs`의 `BasePos`). Rust판 `fine_tick`와 같은 규칙이며, 두 판을 함께 고친다.
- 예전에는 192분할에 먼저 반올림하고 칸이 겹칠 때만 768분할을 썼다. 그래서 5·7연음처럼 격자 밖에 놓인 노트가 최대 1/384마디(BPM 120에서 5.2ms) 어긋났다. **192분할로 되돌리지 말 것.**
- 전체 2,247개 채보를 sxtg2 파서로 다시 읽은 비교: 못 찾은 노트 4 → 0개(최대 0.96ms). 거의 모든 채보가 원래 192분할에 맞아 다시 뽑지 않아도 된다.
- **왕복 대조(2026-12-24, 2026-12-26에 sxtg2 v1.10.2·STARTRAIL v2.18.1로 다시 해도 같음):** 2,247개 채보(노트 1,519,267개)를 sxtg2 모드와 STARTRAIL 모드 v2.14.0 해석기로 다시 읽었다. sxtg2는 모두 0.03ms 안에서 같고, STARTRAIL은 7개만 다르다. 모두 원본이 깨진 `alicein` 16과 `sense` 17_L의 길이 0 게이트·겹친 게이트라 고치지 않는다.
- 두 판 비교(2026-12-23): 2,247개 채보 중 2,245개가 두 판에서 완전히 같고, 둘은 이웃 칸 하나 차이다.
- 테스트: `BmsEventGridPlacementTests` 포함 xUnit 86개 통과.

## 화면 모양 (2026-12-23)

- 시작 화면에 목록 안내(찾는 중·검색 결과 없음·곡 없음)와 미리보기 안내가 나온다. 안내·끌어다 놓기·단축키는 모두 `MainWindow.Guide.cs`에 있고, 곡을 읽고 내보내는 흐름(`MainWindow.axaml.cs`)은 건드리지 않는다. 뷰어 7곳이 같은 파일을 쓴다(이름공간과 목록 이름만 다름).
- 단축키: Ctrl+F 검색, Ctrl+E 폴더째 추출, Ctrl+S `.bms` 내보내기, F5 다시 스캔, 경로 칸에서 Enter.
- 스캔 중인지는 상태 문구가 `중...`으로 끝나는지로 판단한다. 문구를 바꿀 때 이 끝말을 지킨다.
- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.

## 곡 목록과 자켓 (2026-12-23)

- 왼쪽 목록은 리듬게임 곡 목록처럼 **맨 왼쪽에 자켓**이 온다. 자켓을 빼거나 글자만 있는 목록으로 되돌리지 말 것(사용자 요청).
- 자켓 출처: `thumbnail_assets_all_*.bundle`의 `THUMB_<곡ID>`(256×256). 상세 화면의 16:9 커버와 다른 그림이다. 265곡 중 `waccamedley`만 썸네일이 없다.
- 제목 출처: `resources.assets`의 `SXGT_TextAsset - Data_Track`(정식 곡 표)과 `sharedassets0.assets`의 `LocalizeText - Item_Tracks`(곡 아이콘 이름). 둘 다 Lyrebird로 잠겨 있고 `LyrebirdDecrypter.DecryptUnicode`로 푼다. 두 곳에 모두 없는 약 40곡은 곡 ID로 보여 준다. 정식 표에 없는 83곡의 작곡가는 게임 폴더에 없다(잠긴 글 자료를 모두 풀어 확인, 2026-12-23). 난이도는 `aa\catalog.json`에 적힌 채보 이름(`SXGTBIN_03` → 3)에서 얻는다. 정식 표가 있는 182곡 중 179곡에서 표와 같았고, `starlight`·`mystic`처럼 번호가 없는 채보는 뺀다.
- 채보가 없는 번들 12개(공용 그림·썸네일 묶음 등)는 곡이 아니므로 목록에서 뺐다(277줄 → 265곡).
- 화면에 보이는 제목·아티스트는 목록과 상세 제목에만 쓴다. BMS의 `#TITLE`과 추출 폴더 이름은 전과 같다.
- `Jackets/`와 `Styles/SongList.axaml`은 BMS 뷰어 8곳이 함께 쓰는 같은 파일이다. **한 곳만 고치지 말 것.** 게임마다 다른 것은 자켓 위치(`JacketRef`)와 제목을 정하는 부분뿐이다.
- 읽는 방식: 화면에 보이는 줄만 요청하고, 방금 보인 것부터 작업자 2개가 읽는다. 한 파일은 한 작업자만 연다. 번들은 풀지 않고 필요한 조각만 읽는다(`unpackIfPacked: false`).
- 줄인 그림(짧은 변 112px)은 `%LOCALAPPDATA%\hwa-bms-viewer\jackets\startrail`에 남아 다음 실행 때 바로 나온다. 게임 파일의 크기나 수정 시각이 바뀌면 새로 읽고, 4000장을 넘으면 오래된 것부터 지운다. 폴더를 통째로 지워도 된다.
- 자켓을 읽지 못하면 ♪ 칸으로 두고 목록·변환·추출은 그대로 돌아간다.
- 확인: 실제 게임 자료로 모든 곡의 자켓을 읽어 보고, 창 없이 띄운 앱에서 목록·선택·중간으로 바로 내리기를 그림으로 확인했다.
