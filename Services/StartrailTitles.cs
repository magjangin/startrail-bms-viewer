using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Hwa.Jackets;
using RhythmBmsViewer.Core.Parsers;

namespace RhythmBmsViewer.Core.Services;

public sealed record SongTitle(string Title, string? Artist, string? Level);

/// <summary>
/// 게임 안의 곡 표에서 화면에 나오는 제목·작곡가·난이도를 읽는다. 표도 채보처럼 Lyrebird 방식으로 잠겨 있다.
/// <list type="bullet">
/// <item><c>resources.assets</c>의 <c>SXGT_TextAsset - Data_Track</c>: 정식 곡 표. 나중에 더해진 곡은 없다.</item>
/// <item><c>sharedassets0.assets</c>의 <c>LocalizeText - Item_Tracks</c>: 곡 아이콘 이름("제목 아이콘 A"). 위 표에 없는 곡의 제목만 얻는다.</item>
/// </list>
/// 두 곳 모두에 없는 곡은 곡 ID를 그대로 보여 준다. 나중에 더해진 곡의 작곡가는 게임 폴더에 없고, 난이도는 채보 이름에서 얻는다.
/// </summary>
public static partial class StartrailTitles
{
    public static IReadOnlyDictionary<string, SongTitle> Load(string dataDir)
    {
        var result = new Dictionary<string, SongTitle>(StringComparer.OrdinalIgnoreCase);
        if (ReadTable(Path.Combine(dataDir, "resources.assets"), "SXGT_TextAsset - Data_Track") is { } tracks) AddTracks(tracks, result);
        if (ReadTable(Path.Combine(dataDir, "sharedassets0.assets"), "LocalizeText - Item_Tracks") is { } items) AddItemNames(items, result);
        return result;
    }

    private static string? ReadTable(string path, string name)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var file = new UnityAssetFile(path);
            if (file.ReadText(name) is not { } bytes) return null;
            string text = Encoding.UTF8.GetString(bytes);
            return LyrebirdDecrypter.LooksEncrypted(text) ? LyrebirdDecrypter.DecryptUnicode(text) : text;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[StartrailBmsViewer] 곡 표 '{name}'를 읽지 못했습니다: {ex.Message}"); // 제목 없이 곡 ID로 보여 준다.
            return null;
        }
    }

    /// <summary>열: 번호, ID, Level_STD, Level_LITE, DisplayName, DisplayName_EN, Composer, …</summary>
    public static void AddTracks(string csv, IDictionary<string, SongTitle> result)
    {
        foreach (var row in ParseCsv(csv))
        {
            if (row.Count < 7 || !int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) continue;
            string id = row[1].Trim(), title = row[4].Trim();
            if (id.Length == 0 || title.Length == 0) continue;
            string level = string.Join(" / ", row[2].Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(x => x.TrimStart('0')));
            result.TryAdd(id, new SongTitle(title, row[6].Trim(), level));
        }
    }

    /// <summary>열: "곡ID_icon_0", 한국어, 일본어, 영어 이름</summary>
    public static void AddItemNames(string csv, IDictionary<string, SongTitle> result)
    {
        foreach (var row in ParseCsv(csv))
        {
            if (row.Count < 2 || !row[0].EndsWith("_icon_0", StringComparison.Ordinal)) continue;
            string title = IconSuffix().Replace(row[1], string.Empty).Trim();
            if (title.Length > 0) result.TryAdd(row[0][..^"_icon_0".Length], new SongTitle(title, null, null));
        }
    }

    /// <summary>Addressables 목차(<c>aa/catalog.json</c>)에 적힌 채보 이름으로 곡마다의 난이도를 얻는다. 번들을 하나도 열지 않는다.</summary>
    public static IReadOnlyDictionary<string, string> LoadChartLevels(string catalogPath)
    {
        try
        {
            if (File.Exists(catalogPath)) return ChartLevels(File.ReadAllText(catalogPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[StartrailBmsViewer] 목차를 읽지 못했습니다: {ex.Message}"); // 난이도 없이 보여 준다.
        }
        return new Dictionary<string, string>();
    }

    /// <summary>
    /// <c>SXGTBIN_03</c>의 번호가 기본 난이도다. 정식 표가 있는 182곡 중 179곡에서 표와 같았다.
    /// <c>starlight</c>처럼 번호가 없는 특별 채보의 난이도는 알 수 없어 뺀다.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ChartLevels(string catalog) => NumberedChart().Matches(catalog)
        .GroupBy(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => string.Join(" / ", g.Distinct().Order()), StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex("Assets/Tracks/([^/\"]+)/SXGTBIN_([0-9]{1,3})\\.", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedChart();

    [GeneratedRegex(@"\s*아이콘(\s+[A-Z])?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex IconSuffix();

    /// <summary>쉼표 표. 큰따옴표로 묶인 칸 안의 쉼표·줄바꿈·<c>""</c>를 그대로 살린다.</summary>
    public static IEnumerable<List<string>> ParseCsv(string text)
    {
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n')
            {
                row.Add(cell.ToString().TrimEnd('\r'));
                cell.Clear();
                yield return row;
                row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            yield return row;
        }
    }
}
