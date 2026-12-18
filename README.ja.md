[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# startrail-bms-viewer

**Sixtar Gate: STARTRAIL** 専用のスタンドアロン・バンドル BMS ビューア & エクスポーターです。

## 主な機能
- `aa\StandaloneWindows64\*_assets_all_*.bundle` 内の `SXGTBIN_*` を `LyrebirdDecrypter` + `MikazukiParser` で解析
- `<楽曲ID>_jacket`（`16:9` の長方形）カバーアートと `<楽曲ID>.bank`（FSB5 Vorbis `.ogg`）オーディオを抽出
- `#BMSEDITER_PROFILE startrail`（`11, 12, 13, 14, 15, 18` チャンネル、ホールド `02`/`03`、ゲート `04`/`05`）形式で `.bms` を生成

## 技術スタック
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## ビルドと実行
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```
