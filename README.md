[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# startrail-bms-viewer

**Sixtar Gate: STARTRAIL** 전용 독립 번들 BMS 뷰어 & 추출기입니다.

## 주요 기능
- 곡 목록: 게임 화면처럼 맨 왼쪽에 자켓이 보이고 곡 제목·아티스트·난이도로 보여 주며, 제목·아티스트·ID로 검색됩니다.
- `aa\StandaloneWindows64\*_assets_all_*.bundle`의 `SXGTBIN_*`을 `LyrebirdDecrypter` + `MikazukiParser`로 파싱
- `<곡ID>_jacket` (`16:9` 직사각형) 커버 및 `<곡ID>.bank` (FSB5 Vorbis `.ogg`) 오디오 추출
- `#BMSEDITER_PROFILE startrail` (`16` LL, `11` L, `12` R, `13` RR, `14` LT, `15` RT, `18` GATE 채널, 홀드 `02`/`03`, 게이트 열림/닫힘 `04`/`05`) 규격으로 `.bms` 생성. sxtg2 모드가 읽는 레인과 같아 다시 넣으면 원래 건반에 놓입니다. 마디선·연출 마커는 노트가 아니므로 내보내지 않습니다.

## 사용 팁
- 게임 폴더는 **폴더 찾기…**로 고르거나 창에 끌어다 놓으면 됩니다.
- 단축키: `Ctrl+F` 검색, `Ctrl+E` 폴더째 추출, `Ctrl+S` `.bms` 내보내기, `F5` 다시 스캔

## BMS 출력 규칙
- 채널·키음 코드는 위 `#BMSEDITER_PROFILE` 규격을 따릅니다.
- 오디오 오프셋: `#TPO::VAL`(ms)만큼 0마디가 음원보다 늦게 시작하므로 `-TPO` 값을 기록합니다. `#BMSEDITER_OFFSET <ms>`는 `#BMSEDITER_PROFILE` 바로 아래에 `0.####` 형식으로 쓰며, 0이면 생략합니다 (에디터 규칙: 차트 시각 = 오디오 시각 + ms/1000, ±60000ms 제한).
- 충돌 처리: 같은 채널·같은 칸(한 마디 768분할)에 이벤트가 겹치면 덮어쓰지 않습니다. 홀드 끝이 우선이며 바로 이어지는 홀드 시작/노트는 1/768마디 뒤로 밀고, 서로 다른 시각이 반올림으로 겹친 경우 시각 순서대로 옆 칸에 놓습니다. 같은 순간의 동시 노트는 버리지 않고 1/768마디 옆 빈 칸에 놓습니다. 양옆 칸까지 차 있을 때만 하나로 합쳐지고 상태 표시줄에 `N개 노트가 겹쳐 합쳐졌습니다` 경고가 표시됩니다.
- BPM 테이블: BPM 값은 출력 자릿수(소수 셋째 자리)로 반올림해 중복 없이 `#BPM01~FF`에 등록하며, 255종을 넘으면 이후 변경은 출력하지 못하고 경고를 표시합니다.
- 파일 이름: 번들/에셋 이름의 Windows 금지 문자(`<>:"/\|?*`, 제어 문자)는 `_`로 바꾸고 끝의 점·공백을 지우며, 예약어(`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1~9`, `LPT1~9`)는 앞에 `_`를 붙입니다. 한 번의 폴더째 추출 안에서 같은 이름은 `이름 (2).bms`처럼 번호를 붙입니다.

## 알려진 한계
- 연속 홀드(끝과 다음 시작이 같은 순간)는 다음 시작이 1/768마디 늦게 기록됩니다.
- `#TPO`가 음원 시작 기준 ms라는 해석은 파서 모델 기준이며, 실제 게임 음원과의 싱크는 아직 검증되지 않았습니다.
- 게이트 홀드는 `04`/`05`, 닫히지 않은 게이트 시작은 게이트 단노트 `04`로 출력합니다.

## 기술 스택
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 빌드 및 실행
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet test StartrailBmsViewer.Tests\StartrailBmsViewer.Tests.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```

- 단위 테스트: xUnit 86개 (`StartrailBmsViewer.Tests`)
- 단일 파일 EXE 패키징: `publish.bat` (`publish\StartrailBmsViewer.exe`, `win-x64`)
