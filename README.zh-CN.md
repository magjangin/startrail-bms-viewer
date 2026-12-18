[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# startrail-bms-viewer

**Sixtar Gate: STARTRAIL** 专用的独立资源包 BMS 查看器与导出工具。

## 主要功能
- 用 `LyrebirdDecrypter` + `MikazukiParser` 解析 `aa\StandaloneWindows64\*_assets_all_*.bundle` 中的 `SXGTBIN_*`
- 提取 `<曲目ID>_jacket`（`16:9` 长方形）封面图和 `<曲目ID>.bank`（FSB5 Vorbis `.ogg`）音频
- 按 `#BMSEDITER_PROFILE startrail`（`11, 12, 13, 14, 15, 18` 通道，长按 `02`/`03`，门 `04`/`05`）格式生成 `.bms`

## 技术栈
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 构建与运行
```powershell
dotnet build StartrailBmsViewer.csproj -c Release
dotnet run --project StartrailBmsViewer.csproj -c Release
```
