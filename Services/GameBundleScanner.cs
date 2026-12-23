using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using Fmod5Sharp;
using Fmod5Sharp.FmodTypes;
using Hwa.Jackets;
using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Parsers;

namespace RhythmBmsViewer.Core.Services;

public static class GameBundleScanner
{
    public static string GetDefaultGamePath(GameKind game) => game switch
    {
        GameKind.Stargazer => @"H:\steam\steamapps\common\Sixtar Gate STARGAZER",
        GameKind.Startrail => @"H:\steam\steamapps\common\Sixtar Gate STARTRAIL",
        GameKind.Grc => Directory.Exists(@"H:\GUNVOLT RECORDS Cychronicle hwa")
            ? @"H:\GUNVOLT RECORDS Cychronicle hwa"
            : @"H:\steam\steamapps\common\GUNVOLT RECORDS Cychronicle",
        _ => string.Empty
    };

    public static IReadOnlyList<SongEntry> ScanSongs(GameKind game, string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return [];

        return game switch
        {
            GameKind.Stargazer => ScanStargazer(gameRoot),
            GameKind.Startrail => ScanStartrail(gameRoot),
            GameKind.Grc => ScanGrc(gameRoot),
            _ => []
        };
    }

    private static IReadOnlyList<SongEntry> ScanStargazer(string gameRoot)
    {
        var saDir = Path.Combine(gameRoot, "Sixtar Gate STARGAZER_Data", "StreamingAssets");
        var tracksDir = Path.Combine(saDir, "Tracks");
        if (!Directory.Exists(tracksDir)) return [];

        string jacketsBundle = Path.Combine(saDir, "Common", "jackets");
        string? coverBundle = File.Exists(jacketsBundle) ? jacketsBundle : null;

        var list = new List<SongEntry>();
        foreach (var file in Directory.GetFiles(tracksDir))
        {
            if (Path.HasExtension(file)) continue;
            string songId = Path.GetFileName(file);
            var charts = new List<ChartSlot>();
            string manifestPath = file + ".manifest";
            if (File.Exists(manifestPath))
            {
                foreach (var line in File.ReadLines(manifestPath))
                {
                    var trimmed = line.Trim();
                    if (trimmed.StartsWith("- Assets/", StringComparison.Ordinal) &&
                        trimmed.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        string chartName = Path.GetFileNameWithoutExtension(trimmed);
                        charts.Add(new ChartSlot(chartName, file));
                    }
                }
            }
            if (charts.Count == 0)
                charts.Add(new ChartSlot("default", file));

            list.Add(new SongEntry(GameKind.Stargazer, songId, songId, file, charts, coverBundle, songId, null, file, "track"));
        }
        list.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    /// <summary>곡 번들과 이름 모양만 같은 화면 자료. 곡 목록에 나오면 채보가 없는 빈 줄이 된다.</summary>
    private static readonly HashSet<string> NonSongBundles = new(StringComparer.OrdinalIgnoreCase)
    {
        "banner", "contents", "coursejacket", "coursethumbnail", "emoticon", "icon", "licensetest",
        "live2dcharacter", "select", "session", "thumbnail", "videoclip",
    };

    private static IReadOnlyList<SongEntry> ScanStartrail(string gameRoot)
    {
        var saDir = Path.Combine(gameRoot, "Sixtar Gate STARTRAIL_Data", "StreamingAssets");
        var aaDir = Path.Combine(saDir, "aa", "StandaloneWindows64");
        if (!Directory.Exists(aaDir)) return [];

        var titles = StartrailTitles.Load(Path.Combine(gameRoot, "Sixtar Gate STARTRAIL_Data"));
        var chartLevels = StartrailTitles.LoadChartLevels(Path.Combine(saDir, "aa", "catalog.json"));
        // 게임이 곡 고르는 화면에 쓰는 정사각 썸네일. 곡 번들의 자켓(16:9, 곡당 수십 MB)을 열지 않아도 된다.
        string? thumbnails = Directory.GetFiles(aaDir, "thumbnail_assets_all_*.bundle").FirstOrDefault();

        var list = new List<SongEntry>();
        foreach (var file in Directory.GetFiles(aaDir, "*_assets_all_*.bundle"))
        {
            string fname = Path.GetFileName(file);
            int idx = fname.IndexOf("_assets_all_", StringComparison.OrdinalIgnoreCase);
            if (idx <= 0) continue;
            string songId = fname[..idx];
            if (songId.StartsWith("adventure_", StringComparison.OrdinalIgnoreCase) ||
                songId.StartsWith("localization", StringComparison.OrdinalIgnoreCase) ||
                songId.StartsWith("common", StringComparison.OrdinalIgnoreCase))
                continue;

            string bankPath = Path.Combine(saDir, songId + ".bank");
            if (NonSongBundles.Contains(songId) && !File.Exists(bankPath)) continue;
            var title = titles.GetValueOrDefault(songId);
            list.Add(new SongEntry(
                GameKind.Startrail,
                songId,
                songId,
                file,
                [], // 선택 시 번들에서 SXGTBIN_* 지연 로드
                file,
                songId + "_jacket",
                File.Exists(bankPath) ? bankPath : null
            )
            {
                GameTitle = title?.Title,
                Artist = title?.Artist,
                Level = title?.Level ?? chartLevels.GetValueOrDefault(songId),
                Jacket = thumbnails != null ? new JacketRef(thumbnails, "#THUMB_" + songId) : new JacketRef(file, songId + "_jacket"),
            });
        }
        list.Sort((a, b) => string.Compare(a.ListTitle, b.ListTitle, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    private static IReadOnlyList<SongEntry> ScanGrc(string gameRoot)
    {
        var aaDir = Path.Combine(gameRoot, "GUNVOLT_RECORDS_Cychronicle_Data", "StreamingAssets", "aa", "StandaloneWindows64");
        var bundleFiles = new List<string>();
        if (Directory.Exists(aaDir))
            bundleFiles.AddRange(Directory.GetFiles(aaDir, "*.bundle"));

        var addonDir = Path.Combine(gameRoot, "DataAddon");
        if (Directory.Exists(addonDir))
            bundleFiles.AddRange(Directory.GetFiles(addonDir, "*.bundle", SearchOption.AllDirectories));

        if (bundleFiles.Count == 0) return [];

        var musicBundles = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var coverBundles = new ConcurrentDictionary<string, (string BundlePath, string AssetName)>(StringComparer.OrdinalIgnoreCase);
        var audioBundles = new ConcurrentDictionary<string, (string BundlePath, string AssetName)>(StringComparer.OrdinalIgnoreCase);
        var chartEntries = new ConcurrentBag<(string SongId, string ChartName, string BundlePath)>();

        Parallel.ForEach(bundleFiles, file =>
        {
            var am = new AssetsManager();
            try
            {
                var bun = am.LoadBundleFile(file);
                var afile = LoadPrimaryAssetsFile(am, bun);
                if (afile == null) return;
                foreach (var info in afile.file.AssetInfos)
                {
                    var typeId = (AssetClassID)info.TypeId;
                    if (typeId == AssetClassID.TextAsset)
                    {
                        var bf = am.GetBaseField(afile, info);
                        if (bf == null) continue;
                        string name = bf["m_Name"].AsString ?? string.Empty;
                        var scriptField = bf["m_Script"];
                        if (scriptField.IsDummy) continue;
                        var bytes = scriptField.AsByteArray;
                        if (bytes == null || bytes.Length < 10) continue;
                        string head = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 120));

                        if (head.Contains("\"allNoteData\"", StringComparison.Ordinal))
                        {
                            string songId = StripDifficultySuffix(name);
                            chartEntries.Add((songId, name, file));
                        }
                        else if (head.Contains("\"bpmMap\"", StringComparison.Ordinal))
                        {
                            musicBundles[name] = file;
                        }
                    }
                    else if (typeId == AssetClassID.Texture2D)
                    {
                        var bf = am.GetBaseField(afile, info);
                        if (bf == null) continue;
                        string name = bf["m_Name"].AsString ?? string.Empty;
                        if (name.StartsWith("ArtWork_", StringComparison.OrdinalIgnoreCase))
                        {
                            string key = name["ArtWork_".Length..];
                            if (key.EndsWith("_Local", StringComparison.OrdinalIgnoreCase))
                                key = key[..^"_Local".Length];
                            coverBundles.TryAdd(key, (file, name));
                        }
                    }
                    else if (typeId == AssetClassID.AudioClip)
                    {
                        var bf = am.GetBaseField(afile, info);
                        if (bf == null) continue;
                        string name = bf["m_Name"].AsString ?? string.Empty;
                        if (name.StartsWith("PCD_RHYTHM_", StringComparison.OrdinalIgnoreCase))
                        {
                            string key = name["PCD_RHYTHM_".Length..];
                            audioBundles.TryAdd(key, (file, name));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 비차트 번들 무시
                Trace.WriteLine($"[StartrailBmsViewer] ScanGrc skipped '{file}': {ex.Message}");
            }
            finally
            {
                am.UnloadAll(true); // 번들 파일 핸들 해제 (게임 폴더 파일 잠금 방지)
            }
        });

        var grouped = chartEntries
            .GroupBy(e => e.SongId, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                musicBundles.TryGetValue(g.Key, out var musicBundle);
                if (!coverBundles.TryGetValue(g.Key, out var cover) &&
                    g.Key.EndsWith("_FULL", StringComparison.OrdinalIgnoreCase))
                {
                    coverBundles.TryGetValue(g.Key[..^"_FULL".Length], out cover);
                }
                audioBundles.TryGetValue(g.Key, out var audio);
                var slots = g.OrderBy(x => x.ChartName, StringComparer.OrdinalIgnoreCase)
                             .Select(x => new ChartSlot(x.ChartName, x.BundlePath, musicBundle))
                             .ToList();
                return new SongEntry(GameKind.Grc, g.Key, g.Key, slots[0].BundlePath, slots, cover.BundlePath, cover.AssetName, null, audio.BundlePath, audio.AssetName);
            })
            .OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return grouped;
    }

    private static string StripDifficultySuffix(string name)
    {
        foreach (var suffix in new[] { "_EASY", "_NORMAL", "_HARD", "_EXPART", "_EXPERT" })
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return name[..^suffix.Length];
        }
        return name;
    }

    /// <summary>
    /// 커버와 차트 목록이 같은 번들에 있는 곡(STARTRAIL)을 한 번만 열어 함께 읽는다.
    /// </summary>
    public static ((int Width, int Height, byte[] Bgra)? Cover, IReadOnlyList<ChartSlot> Slots) LoadSongPreview(SongEntry song)
    {
        string coverBundle = song.CoverBundlePath ?? song.BundlePath;
        if (song.Charts.Count == 0 &&
            !string.IsNullOrWhiteSpace(song.BundlePath) &&
            string.Equals(coverBundle, song.BundlePath, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(song.BundlePath))
        {
            var am = new AssetsManager();
            try
            {
                using var fs = File.OpenRead(song.BundlePath);
                var bun = am.LoadBundleFile(fs, song.BundlePath, unpackIfPacked: true);
                var afile = LoadPrimaryAssetsFile(am, bun);
                if (afile == null) return (null, []);
                var slots = ReadChartSlots(am, afile, song.BundlePath);
                (int Width, int Height, byte[] Bgra)? cover = null;
                try
                {
                    cover = ReadCoverBgra(am, bun, afile, song);
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[StartrailBmsViewer] Cover load failed for '{song.Id}': {ex.Message}");
                }
                return (cover, slots);
            }
            finally
            {
                am.UnloadAll(true);
            }
        }

        return (LoadCoverBgra(song), LoadChartSlots(song));
    }

    public static IReadOnlyList<ChartSlot> LoadChartSlots(SongEntry song)
    {
        if (song.Charts.Count > 0) return song.Charts;
        if (string.IsNullOrWhiteSpace(song.BundlePath) || !File.Exists(song.BundlePath))
            return [];

        var am = new AssetsManager();
        try
        {
            using var fs = File.OpenRead(song.BundlePath);
            var bun = am.LoadBundleFile(fs, song.BundlePath, unpackIfPacked: false);
            var afile = LoadPrimaryAssetsFile(am, bun);
            return afile != null ? ReadChartSlots(am, afile, song.BundlePath) : [];
        }
        finally
        {
            am.UnloadAll(true);
        }
    }

    private static IReadOnlyList<ChartSlot> ReadChartSlots(AssetsManager am, AssetsFileInstance afile, string bundlePath)
    {
        var slots = new List<ChartSlot>();
        foreach (var info in afile.file.AssetInfos)
        {
            if ((AssetClassID)info.TypeId != AssetClassID.TextAsset) continue;
            var bf = am.GetBaseField(afile, info);
            if (bf == null) continue;
            string name = bf["m_Name"].AsString ?? string.Empty;
            if (name.StartsWith("SXGTBIN_", StringComparison.OrdinalIgnoreCase))
                slots.Add(new ChartSlot(name, bundlePath));
        }
        slots.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return slots;
    }

    public static ParsedChart LoadChart(SongEntry song, ChartSlot slot)
    {
        return LoadStartrailChart(song, slot);
    }

    /// <summary>
    /// 같은 번들에 들어 있는 여러 난이도 차트를 번들 한 번의 로드로 일괄 파싱한다.
    /// </summary>
    public static IReadOnlyList<ParsedChart> LoadCharts(SongEntry song, IReadOnlyList<ChartSlot> slots)
    {
        if (slots.Count == 0) return [];
        if (slots.Count == 1) return [LoadChart(song, slots[0])];

        var rawByIndex = new string?[slots.Count];
        foreach (var group in slots.Select((slot, index) => (slot, index))
                                   .GroupBy(x => x.slot.BundlePath, StringComparer.OrdinalIgnoreCase))
        {
            var wanted = new HashSet<string>(group.Select(x => x.slot.Name), StringComparer.OrdinalIgnoreCase);
            var found = ReadTextAssets(group.Key, wanted);
            foreach (var (slot, index) in group)
            {
                if (found.TryGetValue(slot.Name, out var raw))
                    rawByIndex[index] = raw;
            }
        }

        var charts = new List<ParsedChart>(slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            string raw = rawByIndex[i]
                ?? throw new InvalidDataException($"STARTRAIL 차트 '{slots[i].Name}'를 찾을 수 없습니다.");
            charts.Add(MikazukiParser.Parse(GameKind.Startrail, song.Id, slots[i].Name, ToPlainChart(song, raw)));
        }
        return charts;
    }

    private static ParsedChart LoadStargazerChart(SongEntry song, ChartSlot slot) =>
        throw new NotSupportedException();

    private static ParsedChart LoadStartrailChart(SongEntry song, ChartSlot slot)
    {
        string raw = ReadTextAsset(slot.BundlePath, slot.Name)
            ?? throw new InvalidDataException($"STARTRAIL 차트 '{slot.Name}'를 찾을 수 없습니다.");
        return MikazukiParser.Parse(GameKind.Startrail, song.Id, slot.Name, ToPlainChart(song, raw));
    }

    /// <summary>복호화하고, BPM 구간이 깨진 채보면 같은 곡 다른 난이도의 구간을 빌린다.</summary>
    private static string ToPlainChart(SongEntry song, string raw)
    {
        string plain = Decode(raw);
        if (!MikazukiParser.HasBrokenTempo(plain))
            return plain;

        foreach (var group in LoadChartSlots(song).GroupBy(s => s.BundlePath, StringComparer.OrdinalIgnoreCase))
        {
            var names = new HashSet<string>(group.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            var sibling = ReadTextAssets(group.Key, names).Values.Select(Decode).FirstOrDefault(t => !MikazukiParser.HasBrokenTempo(t));
            if (sibling != null)
                return MikazukiParser.BorrowTempo(plain, sibling);
        }
        return plain;

        static string Decode(string text) => LyrebirdDecrypter.LooksEncrypted(text) ? LyrebirdDecrypter.Decrypt(text) : text;
    }

    private static ParsedChart LoadGrcChart(SongEntry song, ChartSlot slot) =>
        throw new NotSupportedException();

    private static string? ReadTextAsset(string bundlePath, string assetName)
    {
        var map = ReadTextAssets(bundlePath, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { assetName });
        return map.GetValueOrDefault(assetName);
    }

    private static Dictionary<string, string> ReadTextAssets(string bundlePath, IReadOnlySet<string> assetNames)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var am = new AssetsManager();
        try
        {
            using var fs = File.OpenRead(bundlePath);
            var bun = am.LoadBundleFile(fs, bundlePath, unpackIfPacked: false);
            var afile = LoadPrimaryAssetsFile(am, bun);
            if (afile == null) return result;
            foreach (var info in afile.file.AssetInfos)
            {
                if ((AssetClassID)info.TypeId != AssetClassID.TextAsset) continue;
                var bf = am.GetBaseField(afile, info);
                if (bf == null) continue;
                string name = bf["m_Name"].AsString ?? string.Empty;
                if (!assetNames.Contains(name)) continue;
                var scriptField = bf["m_Script"];
                if (scriptField.IsDummy) continue;
                var bytes = scriptField.AsByteArray;
                if (bytes == null) continue;
                result[name] = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                if (result.Count == assetNames.Count)
                    break;
            }
            return result;
        }
        finally
        {
            am.UnloadAll(true);
        }
    }

    private static AssetsFileInstance? LoadPrimaryAssetsFile(AssetsManager am, BundleFileInstance bun)
    {
        var dirInfos = bun?.file?.BlockAndDirInfo?.DirectoryInfos;
        if (dirInfos == null || dirInfos.Count == 0)
            return null;

        // 일반 번들은 0번이 직렬화 에셋 파일이지만, 리소스 파일이 앞에 오는 경우를 대비해 폴백 탐색한다.
        for (int i = 0; i < dirInfos.Count; i++)
        {
            string entryName = dirInfos[i].Name ?? string.Empty;
            if (i > 0 && (entryName.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ||
                          entryName.EndsWith(".resource", StringComparison.OrdinalIgnoreCase)))
                continue;
            try
            {
                var inst = am.LoadAssetsFileFromBundle(bun, i, loadDeps: false);
                if (inst?.file != null)
                    return inst;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[StartrailBmsViewer] Bundle entry {i} ('{entryName}') load skipped: {ex.Message}");
            }
        }
        return null;
    }

    public static (int Width, int Height, byte[] Bgra)? LoadCoverBgra(SongEntry song)
    {
        string? bundlePath = song.CoverBundlePath ?? song.BundlePath;
        if (string.IsNullOrWhiteSpace(bundlePath) || !File.Exists(bundlePath))
            return null;

        var am = new AssetsManager();
        try
        {
            using var fs = File.OpenRead(bundlePath);
            var bun = am.LoadBundleFile(fs, bundlePath, unpackIfPacked: true);
            var afileInst = LoadPrimaryAssetsFile(am, bun);
            return afileInst != null ? ReadCoverBgra(am, bun, afileInst, song) : null;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[StartrailBmsViewer] Cover load failed for '{song.Id}': {ex.Message}");
            return null;
        }
        finally
        {
            am.UnloadAll(true);
        }
    }

    private static (int Width, int Height, byte[] Bgra)? ReadCoverBgra(
        AssetsManager am, BundleFileInstance bun, AssetsFileInstance afileInst, SongEntry song)
    {
        AssetTypeValueField? chosenBf = null;
        foreach (var info in afileInst.file.GetAssetsOfType(AssetClassID.Texture2D))
        {
            var bf = am.GetBaseField(afileInst, info);
            if (bf == null) continue;
            string name = bf["m_Name"].AsString ?? string.Empty;
            if (!string.IsNullOrEmpty(song.CoverAssetName) &&
                string.Equals(name, song.CoverAssetName, StringComparison.OrdinalIgnoreCase))
            {
                chosenBf = bf;
                break;
            }
            if (chosenBf == null && !string.IsNullOrEmpty(song.CoverBundlePath) && song.Game == GameKind.Startrail)
            {
                chosenBf = bf;
            }
            if (name.Contains("jacket", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("cover", StringComparison.OrdinalIgnoreCase) ||
                name.Contains(song.Id, StringComparison.OrdinalIgnoreCase))
            {
                chosenBf = bf;
                if (string.IsNullOrEmpty(song.CoverAssetName))
                    break;
            }
        }

        if (chosenBf == null) return null;
        var tex = TextureFile.ReadTextureFile(chosenBf);
        if (!IsValidTextureSize(tex.m_Width, tex.m_Height))
            return null;
        if ((tex.pictureData == null || tex.pictureData.Length == 0) && !IsValidTextureStreamData(bun, tex))
            return null;

        byte[] rawTex = tex.FillPictureData(afileInst);
        if (rawTex == null || rawTex.Length == 0 || rawTex.Length > MaxResourceBytes)
            return null;

        byte[] bgra = tex.DecodeTextureRaw(rawTex, useBgra: true);
        int w = tex.m_Width;
        int h = tex.m_Height;
        int stride = w * 4;
        int expectedBytes = stride * h;
        if (bgra == null || bgra.Length < expectedBytes || bgra.Length > MaxResourceBytes)
            return null;

        if (bgra.Length == expectedBytes)
        {
            FlipRowsInPlace(bgra, h, stride);
            return (w, h, bgra);
        }

        byte[] flipped = new byte[expectedBytes];
        for (int y = 0; y < h; y++)
        {
            int srcOffset = (h - 1 - y) * stride;
            int dstOffset = y * stride;
            Buffer.BlockCopy(bgra, srcOffset, flipped, dstOffset, stride);
        }
        return (w, h, flipped);
    }

    private static void FlipRowsInPlace(byte[] buffer, int height, int stride)
    {
        if (height <= 1 || stride <= 0)
            return;

        byte[] row = ArrayPool<byte>.Shared.Rent(stride);
        try
        {
            int half = height / 2;
            for (int y = 0; y < half; y++)
            {
                int top = y * stride;
                int bottom = (height - 1 - y) * stride;
                Buffer.BlockCopy(buffer, top, row, 0, stride);
                Buffer.BlockCopy(buffer, bottom, buffer, top, stride);
                Buffer.BlockCopy(row, 0, buffer, bottom, stride);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }

    public static (byte[] Bytes, string Ext)? ExtractAudioBytes(SongEntry song)
    {
        // 1. STARTRAIL: FMOD .bank 파일 내부 FSB5 추출
        if (!string.IsNullOrWhiteSpace(song.AudioBankPath) && File.Exists(song.AudioBankPath))
        {
            try
            {
                long length = new FileInfo(song.AudioBankPath).Length;
                if (length is > 0 and <= MaxResourceBytes)
                {
                    byte[] bankBytes = File.ReadAllBytes(song.AudioBankPath);
                    int searchFrom = 0;
                    while (searchFrom < bankBytes.Length)
                    {
                        int relIdx = bankBytes.AsSpan(searchFrom).IndexOf("FSB5"u8);
                        if (relIdx < 0) break;
                        int fsbIdx = searchFrom + relIdx;
                        byte[] candidate = fsbIdx == 0 ? bankBytes : bankBytes[fsbIdx..];
                        if (FsbLoader.TryLoadFsbFromByteArray(candidate, out var bank) &&
                            bank != null &&
                            bank.Samples.Count > 0 &&
                            bank.Samples[0].RebuildAsStandardFileFormat(out byte[]? audio, out string? ext) &&
                            audio != null &&
                            !string.IsNullOrEmpty(ext))
                        {
                            return (audio, ext);
                        }
                        searchFrom = fsbIdx + 4;
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[StartrailBmsViewer] Bank audio load failed for '{song.Id}': {ex.Message}");
            }
        }

        // 2. STARGAZER / GRC: AssetBundle 내부 AudioClip(FSB5) 추출
        string? bundlePath = song.AudioBundlePath;
        if (string.IsNullOrWhiteSpace(bundlePath) || !File.Exists(bundlePath))
            return null;

        var am = new AssetsManager();
        try
        {
            using var fs = File.OpenRead(bundlePath);
            var bun = am.LoadBundleFile(fs, bundlePath, unpackIfPacked: true);
            var afileInst = LoadPrimaryAssetsFile(am, bun);
            if (afileInst == null) return null;
            foreach (var info in afileInst.file.GetAssetsOfType(AssetClassID.AudioClip))
            {
                var bf = am.GetBaseField(afileInst, info);
                if (bf == null) continue;
                if (!string.IsNullOrEmpty(song.AudioAssetName) &&
                    !string.Equals(bf["m_Name"].AsString, song.AudioAssetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                byte[]? fsbBytes = ReadAudioClipResourceBytes(bun, bf);
                if (fsbBytes == null || fsbBytes.Length == 0) continue;

                if (FsbLoader.TryLoadFsbFromByteArray(fsbBytes, out var bank) &&
                    bank != null &&
                    bank.Samples.Count > 0 &&
                    bank.Samples[0].RebuildAsStandardFileFormat(out byte[]? audio, out string? ext) &&
                    audio != null &&
                    !string.IsNullOrEmpty(ext))
                {
                    return (audio, ext);
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[StartrailBmsViewer] AudioClip load failed for '{song.Id}': {ex.Message}");
            return null;
        }
        finally
        {
            am.UnloadAll(true);
        }
        return null;
    }

    /// <summary>
    /// 텍스처 해상도(BGRA8888 변환 후 크기)가 양수이고 오버플로 없이 <see cref="MaxResourceBytes"/> 이하인지 확인한다.
    /// </summary>
    public static bool IsValidTextureSize(int width, int height) =>
        width > 0 && height > 0 && width <= MaxResourceBytes / 4 / height;

    private static bool IsValidTextureStreamData(BundleFileInstance bunInst, TextureFile tex)
    {
        var sd = tex.m_StreamData;
        if (string.IsNullOrEmpty(sd.path) || sd.size == 0)
            return true;
        if (sd.offset > long.MaxValue || sd.size > MaxResourceBytes || sd.size > int.MaxValue)
            return false;

        string fileName = Path.GetFileName(sd.path);
        if (string.IsNullOrEmpty(fileName))
            return false;

        foreach (var dir in bunInst.file.BlockAndDirInfo.DirectoryInfos)
        {
            if (MatchesDirectoryEntry(dir.Name, fileName))
            {
                var reader = bunInst.file.DataReader;
                long streamLength = reader.BaseStream is { CanSeek: true } s ? s.Length : -1;
                return IsValidResourceSlice(dir.Offset, dir.DecompressedSize, (long)sd.offset, sd.size, streamLength);
            }
        }
        return true;
    }

    private static bool MatchesDirectoryEntry(string dirName, string fileName) =>
        dirName.Equals(fileName, StringComparison.OrdinalIgnoreCase) ||
        dirName.EndsWith("/" + fileName, StringComparison.OrdinalIgnoreCase) ||
        dirName.EndsWith("\\" + fileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 오디오 클립·텍스처 같은 리소스 한 개의 최대 크기. 뷰어 7종이 같은 값을 쓴다.
    /// 정상 게임 데이터는 수십 MB 안쪽이고, 8K RGBA 텍스처(256MB)도 들어간다.
    /// </summary>
    public const long MaxResourceBytes = 512L * 1024 * 1024;

    /// <summary>
    /// 번들 안 리소스 조각(디렉터리 엔트리 기준 offset/size)이 엔트리와 스트림 범위 안에 있고
    /// 상한 이하인지 확인한다. 손상된 값으로 음수 위치를 잡거나 거대한 버퍼를 할당하지 않게 한다.
    /// <paramref name="streamLength"/>가 음수면(길이를 모르는 스트림) 스트림 범위 검사는 건너뛴다.
    /// </summary>
    public static bool IsValidResourceSlice(long dirOffset, long dirSize, long offset, long size, long streamLength)
    {
        if (dirOffset < 0 || dirSize < 0 || offset < 0 || size <= 0)
            return false;
        if (size > MaxResourceBytes || size > int.MaxValue)
            return false;
        if (offset > dirSize || size > dirSize - offset)
            return false;
        if (dirOffset > long.MaxValue - offset)
            return false;
        if (streamLength >= 0)
        {
            if (dirOffset > streamLength || offset > streamLength - dirOffset)
                return false;
            if (size > streamLength - (dirOffset + offset))
                return false;
        }
        return true;
    }

    private static byte[]? ReadAudioClipResourceBytes(BundleFileInstance bunInst, AssetTypeValueField bf)
    {
        var res = bf["m_Resource"];
        if (!res.IsDummy)
        {
            string source = res["m_Source"].AsString;
            long offset = res["m_Offset"].AsLong;
            long size = res["m_Size"].AsLong;
            if (!string.IsNullOrEmpty(source) && size > 0)
            {
                string fileName = Path.GetFileName(source);
                if (!string.IsNullOrEmpty(fileName))
                {
                    foreach (var dir in bunInst.file.BlockAndDirInfo.DirectoryInfos)
                    {
                        if (MatchesDirectoryEntry(dir.Name, fileName))
                        {
                            var reader = bunInst.file.DataReader;
                            long streamLength = reader.BaseStream is { CanSeek: true } s ? s.Length : -1;
                            if (!IsValidResourceSlice(dir.Offset, dir.DecompressedSize, offset, size, streamLength))
                                return null;
                            reader.Position = dir.Offset + offset;
                            byte[] data = reader.ReadBytes((int)size);
                            return data.Length == (int)size ? data : null;
                        }
                    }
                }
            }
        }

        var rawData = bf["m_AudioData"]["Array"];
        if (rawData.IsDummy) return null;
        var bytes = rawData.AsByteArray;
        return bytes != null && bytes.Length > 0 && bytes.Length <= MaxResourceBytes ? bytes : null;
    }
}
