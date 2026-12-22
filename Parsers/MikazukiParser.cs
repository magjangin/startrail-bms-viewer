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
        double decorationEndSec = 0.0;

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
                // 새 마디 시작: 이전 마디 길이만큼 시간/마디 누적
                if (bpmEvents.Count > 0)
                {
                    currentBeat += areaLenBeats;
                    currentTimeSec += areaLenBeats * (240.0 / currentBpm);
                }

                string bpmStr = ExtractToken(line, "BPM:");
                if (double.TryParse(bpmStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) &&
                    double.IsFinite(bpm) && bpm > 0)
                {
                    if (initialBpm <= 0) initialBpm = bpm;
                    if (bpmEvents.Count == 0 || Math.Abs(bpm - currentBpm) > 0.001)
                        bpmEvents.Add(new BpmEvent(offsetSec + currentTimeSec, currentBeat, bpm));
                    currentBpm = bpm;
                }

                var mLen = LenRegex().Match(line);
                if (mLen.Success &&
                    double.TryParse(mLen.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out double num) &&
                    double.TryParse(mLen.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out double den) &&
                    double.IsFinite(num) && double.IsFinite(den) && den > 0)
                {
                    // LEN:[192,48] -> 192/48 = 4.0박 = 1.0마디, LEN:[1028,1] 등도 4박 기준 비율로 정규화
                    double beatsIn4 = num / den;
                    // Mikazuki에서 LEN:[192,48]은 4박(4/4), LEN:[1028,1]은 1마디?
                    // 48분음표 기준 192/48=4.0박, 1028/1은? STARTRAIL 414 BPM에서 1028/1=4박? 확인: VAL:[8,1]..[24,1]은 8/1=8박!
                    // 즉 (num/den)이 박(quarter note) 단위면 /4.0이 마디, 단 192/48=4.0박 -> 4분음표 4개 = 1마디!
                    areaLenBeats = beatsIn4 / 4.0;
                    if (!double.IsFinite(areaLenBeats) || areaLenBeats <= 0) areaLenBeats = 1.0;
                }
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

                double beatInArea = (beatIdx / beatSplit) / 4.0; // 4분음표 4개 = 1.0 마디
                double absBeat = currentBeat + beatInArea;
                double absTime = offsetSec + currentTimeSec + (beatIdx / beatSplit) * (60.0 / currentBpm);
                if (!double.IsFinite(absBeat) || !double.IsFinite(absTime))
                    continue;

                string lnkStr = ExtractToken(line, "LNK:");
                int.TryParse(lnkStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lnk);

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
        }

        // 짝이 안 닫힌 홀드 시작 노트 방어 처리 (게이트는 게이트 단노트 04 유지)
        foreach (var (laneIdx, start) in activeHolds)
            notes.Add(new ParsedNote(start.TimeSec, start.TimeSec, start.Beat, start.Beat, laneIdx, start.LaneName,
                start.Kind == NoteKind.Gate ? NoteKind.Gate : NoteKind.Tap));

        notes = notes.OrderBy(n => n.TimeSec).ToList(); // 같은 시각이면 채보에 적힌 순서를 지킨다 (List.Sort는 뒤섞는다)
        double duration = notes.Count > 0 ? Math.Max(notes.Max(n => n.EndTimeSec), decorationEndSec) : currentTimeSec;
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
