using System.Globalization;
using System.Text.RegularExpressions;
using RhythmBmsViewer.Core.Models;

namespace RhythmBmsViewer.Core.Parsers;

/// <summary>
/// Sixtar Gate: STARGAZER 및 STARTRAIL 공용 Mikazuki (#MKV::10000) 차트 파서.
/// </summary>
public static partial class MikazukiParser
{
    [GeneratedRegex(@"VAL:\[(\d+),(\d+)\]")]
    private static partial Regex ValRegex();

    [GeneratedRegex(@"LEN:\[(\d+),(\d+)\]")]
    private static partial Regex LenRegex();

    public static ParsedChart Parse(GameKind game, string songId, string chartName, string text)
    {
        var lanes = new List<(string Uid, string Lid)>();
        var laneIndexByUid = new Dictionary<string, int>(StringComparer.Ordinal);

        double offsetSec = 0.0;
        double currentTimeSec = 0.0;
        double currentBeat = 0.0; // 1.0 = 4/4 한 마디 (4분음표 4개)
        double currentBpm = 120.0;
        double initialBpm = 0.0;
        double areaLenBeats = 1.0; // 1.0 마디 = 4박

        var bpmEvents = new List<BpmEvent>();
        var notes = new List<ParsedNote>();
        var activeHolds = new Dictionary<int, (double TimeSec, double Beat, string LaneName, NoteKind Kind)>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("#TPO::VAL:", StringComparison.Ordinal))
            {
                if (double.TryParse(line.AsSpan(10), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                    offsetSec = val / 1000.0;
            }
            else if (line.StartsWith("#LNE::", StringComparison.Ordinal))
            {
                string uid = ExtractToken(line, "UID:");
                string lid = ExtractToken(line, "LID:");
                if (string.IsNullOrEmpty(uid)) continue;
                // GateMarker는 장식/오프너이므로 기본 노트 레인 목록에서 후순위 또는 별도 표시
                int idx = lanes.Count;
                lanes.Add((uid, string.IsNullOrEmpty(lid) ? uid : lid));
                laneIndexByUid[uid] = idx;
            }
            else if (line.StartsWith("#ARB::", StringComparison.Ordinal))
            {
                // 새 마디 시작: 이전 마디 길이만큼 시간/마디 누적
                if (bpmEvents.Count > 0)
                {
                    currentBeat += areaLenBeats;
                    currentTimeSec += areaLenBeats * (240.0 / currentBpm);
                }

                string bpmStr = ExtractToken(line, "BPM:");
                if (double.TryParse(bpmStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) && bpm > 0)
                {
                    if (initialBpm <= 0) initialBpm = bpm;
                    if (bpmEvents.Count == 0 || Math.Abs(bpm - currentBpm) > 0.001)
                        bpmEvents.Add(new BpmEvent(offsetSec + currentTimeSec, currentBeat, bpm));
                    currentBpm = bpm;
                }

                var mLen = LenRegex().Match(line);
                if (mLen.Success &&
                    double.TryParse(mLen.Groups[1].Value, out double num) &&
                    double.TryParse(mLen.Groups[2].Value, out double den) &&
                    den > 0)
                {
                    // LEN:[192,48] -> 192/48 = 4.0박 = 1.0마디, LEN:[1028,1] 등도 4박 기준 비율로 정규화
                    double beatsIn4 = num / den;
                    // Mikazuki에서 LEN:[192,48]은 4박(4/4), LEN:[1028,1]은 1마디?
                    // 48분음표 기준 192/48=4.0박, 1028/1은? STARTRAIL 414 BPM에서 1028/1=4박? 확인: VAL:[8,1]..[24,1]은 8/1=8박!
                    // 즉 (num/den)이 박(quarter note) 단위면 /4.0이 마디, 단 192/48=4.0박 -> 4분음표 4개 = 1마디!
                    areaLenBeats = beatsIn4 / 4.0;
                    if (areaLenBeats <= 0) areaLenBeats = 1.0;
                }
            }
            else if (line.StartsWith("#NOT::", StringComparison.Ordinal))
            {
                string ptr = ExtractToken(line, "PTR:");
                if (!laneIndexByUid.TryGetValue(ptr, out int laneIdx)) continue;

                var mVal = ValRegex().Match(line);
                if (!mVal.Success) continue;
                if (!double.TryParse(mVal.Groups[1].Value, out double beatIdx) ||
                    !double.TryParse(mVal.Groups[2].Value, out double beatSplit) ||
                    beatSplit <= 0)
                    continue;

                double beatInArea = (beatIdx / beatSplit) / 4.0; // 4분음표 4개 = 1.0 마디
                double absBeat = currentBeat + beatInArea;
                double absTime = offsetSec + currentTimeSec + (beatIdx / beatSplit) * (60.0 / currentBpm);

                string lnkStr = ExtractToken(line, "LNK:");
                int.TryParse(lnkStr, out int lnk);

                string laneName = lanes[laneIdx].Lid;
                var kind = laneName.Contains("GATE", StringComparison.OrdinalIgnoreCase)
                    ? NoteKind.Gate
                    : (lnk > 0 ? NoteKind.Hold : NoteKind.Tap);

                if (lnk == 1)
                {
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
        }

        // 짝이 안 닫힌 홀드 시작 노트 방어 처리 (게이트는 게이트 단노트 04 유지)
        foreach (var (laneIdx, start) in activeHolds)
            notes.Add(new ParsedNote(start.TimeSec, start.TimeSec, start.Beat, start.Beat, laneIdx, start.LaneName,
                start.Kind == NoteKind.Gate ? NoteKind.Gate : NoteKind.Tap));

        notes.Sort((a, b) => a.TimeSec.CompareTo(b.TimeSec));
        double duration = notes.Count > 0 ? notes.Max(n => n.EndTimeSec) : currentTimeSec;
        if (initialBpm <= 0) initialBpm = 120.0;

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

    private static string ExtractToken(string line, string prefix)
    {
        int idx = line.IndexOf(prefix, StringComparison.Ordinal);
        if (idx < 0) return string.Empty;
        int start = idx + prefix.Length;
        int end = line.IndexOf('/', start);
        return end < 0 ? line[start..] : line[start..end];
    }
}
