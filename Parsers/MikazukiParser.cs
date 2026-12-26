using System.Globalization;
using System.Text.RegularExpressions;
using RhythmBmsViewer.Core.Models;

namespace RhythmBmsViewer.Core.Parsers;

/// <summary>
/// Sixtar Gate: STARGAZER 및 STARTRAIL 공용 Mikazuki (#MKV::10000) 차트 파서.
/// </summary>
public static partial class MikazukiParser
{
    [GeneratedRegex(@"VAL:\[(\d+),(\d+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex ValRegex();

    [GeneratedRegex(@"LEN:\[(-?\d+),(\d+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex LenRegex();

    /// <summary>
    /// 구간 길이가 음수로 깨진 채보인지. 노트는 멀쩡하지만 BPM 구간이 어긋나 있어
    /// (sense 17_L, alicein 16) 같은 곡 다른 난이도의 구간을 빌려야 음악과 맞는다.
    /// </summary>
    public static bool HasBrokenTempo(string text) => text.Contains("/LEN:[-", StringComparison.Ordinal);

    /// <summary>깨진 채보의 #ARB 줄을 같은 곡의 멀쩡한 채보 것으로 바꾼다. 노트는 모두 첫 구간에 적혀 있다.</summary>
    public static string BorrowTempo(string broken, string sibling)
    {
        var areas = sibling.Split('\n').Select(l => l.Trim()).Where(IsArea).ToList();
        var lines = broken.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        int first = lines.FindIndex(l => IsArea(l.Trim()));
        if (areas.Count == 0 || first < 0)
            return broken;
        return string.Join('\n', [.. lines.Take(first), areas[0], .. lines.Skip(first).Where(l => !IsArea(l.Trim())), .. areas.Skip(1)]);

        static bool IsArea(string line) => line.StartsWith("#ARB::", StringComparison.Ordinal);
    }

    public static ParsedChart Parse(GameKind game, string songId, string chartName, string text)
    {
        var lanes = new List<(string Uid, string Lid)>();
        var laneIndexByUid = new Dictionary<string, int>(StringComparer.Ordinal);

        double offsetSec = 0.0;
        double currentBeat = 0.0; // 1.0 = 4/4 한 마디 (4분음표 4개)
        double currentBpm = 120.0;
        double initialBpm = 0.0;
        double areaLenBeats = 1.0; // 1.0 마디 = 4박

        var areas = new List<(double Bpm, double Length)>();
        var cells = new List<(int LaneIdx, double Beat, int Link)>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("#TPO::VAL:", StringComparison.Ordinal))
            {
                if (double.TryParse(line.AsSpan(10), NumberStyles.Float, CultureInfo.InvariantCulture, out double val) &&
                    double.IsFinite(val))
                    offsetSec = val / 1000.0;
            }
            else if (line.StartsWith("#LNE::", StringComparison.Ordinal))
            {
                string uid = ExtractToken(line, "UID:");
                string lid = ExtractToken(line, "LID:");
                if (string.IsNullOrEmpty(uid)) continue;
                int idx = lanes.Count;
                lanes.Add((uid, string.IsNullOrEmpty(lid) ? uid : lid));
                laneIndexByUid[uid] = idx;
            }
            else if (line.StartsWith("#ARB::", StringComparison.Ordinal))
            {
                // 새 구간 시작: 이전 구간 길이만큼 위치 누적
                if (areas.Count > 0)
                    currentBeat += areaLenBeats;

                string bpmStr = ExtractToken(line, "BPM:");
                if (double.TryParse(bpmStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) &&
                    double.IsFinite(bpm) && bpm > 0)
                {
                    if (initialBpm <= 0) initialBpm = bpm;
                    currentBpm = bpm;
                }

                var mLen = LenRegex().Match(line);
                if (mLen.Success &&
                    double.TryParse(mLen.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out double num) &&
                    double.TryParse(mLen.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out double den) &&
                    double.IsFinite(num) && double.IsFinite(den) && den > 0)
                {
                    // 값은 4분음표 박 단위(192/48 = 4박 = 1마디). 0과 음수도 게임처럼 그대로 더한다.
                    areaLenBeats = num / den / 4.0;
                }
                if (initialBpm > 0)
                    areas.Add((currentBpm, areaLenBeats));
            }
            else if (line.StartsWith("#NOT::", StringComparison.Ordinal))
            {
                string ptr = ExtractToken(line, "PTR:");
                if (!laneIndexByUid.TryGetValue(ptr, out int laneIdx)) continue;

                var mVal = ValRegex().Match(line);
                if (!mVal.Success) continue;
                if (!double.TryParse(mVal.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out double beatIdx) ||
                    !double.TryParse(mVal.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out double beatSplit) ||
                    !double.IsFinite(beatIdx) || !double.IsFinite(beatSplit) || beatSplit <= 0)
                    continue;

                double absBeat = currentBeat + beatIdx / beatSplit / 4.0; // 4분음표 4개 = 1.0 마디
                if (!double.IsFinite(absBeat))
                    continue;

                int.TryParse(ExtractToken(line, "LNK:"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int lnk);
                cells.Add((laneIdx, absBeat, lnk));
            }
        }

        // 노트 시각은 적힌 구간이 아니라 전체 위치로 정한다. 노트를 전부 첫 구간에 몰아 적은 채보가 있다.
        var segments = BuildSegments(areas);
        var notes = new List<ParsedNote>();
        var activeHolds = new Dictionary<int, (double TimeSec, double Beat, string LaneName, NoteKind Kind)>();
        double decorationEndSec = 0.0;
        foreach (var (laneIdx, absBeat, lnk) in cells)
        {
            double absTime = offsetSec + TimeAt(segments, absBeat);
            if (!double.IsFinite(absTime))
                continue;

            string laneName = lanes[laneIdx].Lid;
            var role = StartrailLane.RoleOf(laneName);
            if (role == StartrailLaneRole.Decoration)
            {
                // 마디선·연출 마커는 노트가 아니다. 곡 길이를 잴 때만 쓴다.
                decorationEndSec = Math.Max(decorationEndSec, absTime);
                continue;
            }
            var kind = role == StartrailLaneRole.GateOpen
                ? NoteKind.Gate
                : (lnk > 0 ? NoteKind.Hold : NoteKind.Tap);

            if (lnk == 1)
            {
                // 이전 홀드가 닫히지 않은 채 새 시작이 오면 누락 없이 단노트로 확정한다.
                if (activeHolds.TryGetValue(laneIdx, out var prev))
                {
                    notes.Add(new ParsedNote(prev.TimeSec, prev.TimeSec, prev.Beat, prev.Beat, laneIdx, prev.LaneName,
                        prev.Kind == NoteKind.Gate ? NoteKind.Gate : NoteKind.Tap));
                }
                activeHolds[laneIdx] = (absTime, absBeat, laneName, kind);
            }
            else if (lnk == 2 && activeHolds.Remove(laneIdx, out var start))
            {
                notes.Add(new ParsedNote(
                    start.TimeSec,
                    Math.Max(start.TimeSec, absTime),
                    start.Beat,
                    Math.Max(start.Beat, absBeat),
                    laneIdx,
                    start.LaneName,
                    start.Kind == NoteKind.Gate ? NoteKind.Gate : NoteKind.Hold // 게이트 홀드는 04/05로 출력
                ));
            }
            else
            {
                notes.Add(new ParsedNote(absTime, absTime, absBeat, absBeat, laneIdx, laneName, kind));
            }
        }

        var bpmEvents = new List<BpmEvent>();
        foreach (var s in segments)
        {
            if (bpmEvents.Count == 0 || Math.Abs(s.Bpm - bpmEvents[^1].Bpm) > 0.001)
                bpmEvents.Add(new BpmEvent(offsetSec + s.TimeAt(s.FromBeat), s.FromBeat, s.Bpm));
        }

        // 짝이 안 닫힌 홀드 시작 노트 방어 처리 (게이트는 게이트 단노트 04 유지)
        foreach (var (laneIdx, start) in activeHolds)
            notes.Add(new ParsedNote(start.TimeSec, start.TimeSec, start.Beat, start.Beat, laneIdx, start.LaneName,
                start.Kind == NoteKind.Gate ? NoteKind.Gate : NoteKind.Tap));

        notes = notes.OrderBy(n => n.TimeSec).ToList(); // 같은 시각이면 채보에 적힌 순서를 지킨다 (List.Sort는 뒤섞는다)
        double duration = notes.Count > 0 ? Math.Max(notes.Max(n => n.EndTimeSec), decorationEndSec) : TimeAt(segments, currentBeat);
        initialBpm = bpmEvents.Count > 0 ? bpmEvents[0].Bpm : 120.0;

        var laneNames = lanes.Select(l => l.Lid).ToList();
        var preview = text.Length <= 12000 ? text : text[..12000] + "\n... (생략됨)";

        return new ParsedChart(
            game,
            songId,
            chartName,
            initialBpm,
            duration,
            laneNames,
            notes,
            bpmEvents,
            preview
        );
    }

    /// <summary>FromBeat부터 다음 구간 전까지 쓰는 BPM. 시각은 구간의 원래 시작점(AnchorBeat, AnchorSec)에서 잰다.</summary>
    private readonly record struct Segment(double FromBeat, double AnchorBeat, double AnchorSec, double Bpm)
    {
        public double TimeAt(double beat) => AnchorSec + (beat - AnchorBeat) * (240.0 / Bpm);
    }

    /// <summary>
    /// 게임의 Pattern.GetBlockIndexByWeight와 같은 규칙(기계어로 확인, 2026-12-22): 위치 w가 놓이는 구간은
    /// 누적 끝 위치가 w보다 큰 첫 구간이다. 그래서 길이 0·음수 구간은 시간만 옮기고 노트를 받지 않는다.
    /// </summary>
    private static List<Segment> BuildSegments(List<(double Bpm, double Length)> areas)
    {
        var segments = new List<Segment>();
        double beat = 0.0, sec = 0.0, reach = 0.0;
        foreach (var (bpm, length) in areas)
        {
            double end = beat + length;
            if (end > reach)
            {
                segments.Add(new Segment(reach, beat, sec, bpm));
                reach = end;
            }
            sec += length * (240.0 / bpm);
            beat = end;
        }
        if (segments.Count == 0)
            segments.Add(new Segment(0.0, 0.0, 0.0, areas.Count > 0 ? areas[0].Bpm : 120.0));
        return segments;
    }

    private static double TimeAt(List<Segment> segments, double beat)
    {
        int i = segments.Count - 1;
        while (i > 0 && segments[i].FromBeat > beat) i--;
        return segments[i].TimeAt(beat);
    }

    private static string ExtractToken(string line, string prefix)
    {
        int searchFrom = 0;
        while (searchFrom < line.Length)
        {
            int idx = line.IndexOf(prefix, searchFrom, StringComparison.Ordinal);
            if (idx < 0) return string.Empty;
            if (idx == 0 || line[idx - 1] is ':' or '/' or ' ')
            {
                int start = idx + prefix.Length;
                int end = line.IndexOf('/', start);
                return end < 0 ? line[start..] : line[start..end];
            }
            searchFrom = idx + 1;
        }
        return string.Empty;
    }
}
