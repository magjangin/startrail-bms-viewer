[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# startrail-bms-viewer

**Sixtar Gate: STARTRAIL** 専用のスタンドアロン・バンドル BMS ビューア & エクスポーターです。

## 主な機能
- 曲リスト：ゲーム画面のように左端にジャケットを表示し、曲名・アーティスト・難易度も並びます。曲名・アーティスト・IDで検索できます。
- `aa\StandaloneWindows64\*_assets_all_*.bundle` 内の `SXGTBIN_*` を `LyrebirdDecrypter` + `MikazukiParser` で解析
- `<楽曲ID>_jacket`（`16:9` の長方形）カバーアートと `<楽曲ID>.bank`（FSB5 Vorbis `.ogg`）オーディオを抽出
- `#BMSEDITER_PROFILE startrail`（`16` LL、`11` L、`12` R、`13` RR、`14` LT、`15` RT、`18` GATE チャンネル、ホールド `02`/`03`、ゲート開閉 `04`/`05`）形式で `.bms` を生成。sxtg2 モッドが読むレーンと同じなので、読み込み直すと元の鍵盤に置かれます。小節線・演出マーカーはノートではないため出力しません。

## 使い方のヒント
- ゲームフォルダーは **폴더 찾기…**（参照）で選ぶか、ウィンドウにドロップします。
- ショートカット: `Ctrl+F` 検索、`Ctrl+E` フォルダーごと抽出、`Ctrl+S` `.bms` 書き出し、`F5` 再スキャン

## BMS 出力ルール
- チャンネルとキー音コードは上記の `#BMSEDITER_PROFILE` 形式に従います。
- オーディオオフセット: 0 小節目は音源の `#TPO::VAL`（ms）地点から始まるため、`-TPO` を書き込みます。`#BMSEDITER_OFFSET <ms>` は `#BMSEDITER_PROFILE` の直下に `0.####` 形式で書き、0 の場合は省略します（エディタの規則: 譜面時刻 = 音声時刻 + ms/1000、±60000ms 制限）。
- 衝突処理: 同じチャンネル・同じ位置（1 小節 768 分割）に重なったイベントは上書きしません。ホールド終端を優先し、直後のホールド始点/ノートは 1/768 小節後ろへずらし、丸めで重なった別時刻のイベントは時刻順に隣の位置へ置きます。同時ノートは捨てずに 1/768 小節隣の空き位置に置きます。両隣も埋まっている場合だけ 1 つにまとめられ、ステータスバーに「N個のノートが重なってまとめられました」という警告が表示されます。
- BPM テーブル: BPM 値は出力桁（小数第 3 位）で丸めて重複なく `#BPM01〜FF` に登録し、255 種類を超えると以降の変更は出力できず警告を表示します。
- ファイル名: バンドル/アセット名の Windows 禁止文字（`<>:"/\|?*`、制御文字）は `_` に置換し、末尾のドット・空白を削除、予約名（`CON`、`PRN`、`AUX`、`NUL`、`CONIN$`、`CONOUT$`、`COM1〜9`、`LPT1〜9`）には先頭に `_` を付けます。1 回のフォルダ抽出内で同名の場合は `名前 (2).bms` のように番号を付けます。

## 既知の制限
- 連続ホールド（終端と次の始点が同時刻）では、次の始点が 1/768 小節遅れて記録されます。
- `#TPO` を音源先頭からの ms とする解釈はパーサーモデルに基づくもので、実際のゲーム音源との同期は未検証です。
- ゲートホールドは `04`/`05`、閉じられていないゲート始点はゲート単ノート `04` として出力します。

## 技術スタック
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## ビルドと実行
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet test StartrailBmsViewer.Tests\StartrailBmsViewer.Tests.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```

- ユニットテスト: xUnit 86 件 (`StartrailBmsViewer.Tests`)
- 単一ファイル EXE パッケージ: `publish.bat` (`publish\StartrailBmsViewer.exe`, `win-x64`)
