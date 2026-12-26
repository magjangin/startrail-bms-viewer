using System.Globalization;
using System.Text;
using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Parsers;

namespace RhythmBmsViewer.Core.Services;

/// <summary>
/// ParsedChart를 사용자 BMS 에디터(bms editer) 호환 규격(.bms)으로 재구성한다.
/// - #BMSEDITER_PROFILE (startrail / stargazer / gunvolt) 헤더 포함
/// - 에디터 지원 채널(16, 11, 12, 13, 14, 15, 18) 및 게임별 홀드 시작/끝 키음 코드 사용
/// - #BMSEDITER_OFFSET: 0마디가 오디오 시각 T0초에 놓이면 -T0*1000 ms를 기록해 음원과 노트를 맞춘다
/// - 같은 채널·같은 칸 충돌은 덮어쓰지 않고 <see cref="BmsEventGrid"/>로 해소하거나 병합 수를 보고한다
/// </summary>
public static class BmsExporter
{
    private const int MaxBpmTableSize = 255;
    private const double EditorOffsetLimitMs = 60000.0;

    public static string ToBms(ParsedChart chart, string? titleOverride = null) =>
        Export(chart, titleOverride).Text;

    public static BmsExportResult Export(ParsedChart chart, string? titleOverride = null)
    {
        string profile = chart.Game switch
        {
            GameKind.Startrail => "startrail",
            GameKind.Stargazer => "stargazer",
            GameKind.Grc => "gunvolt",
            _ => "startrail"
        };

        double initialBpm = double.IsFinite(chart.InitialBpm) && Math.Round(chart.InitialBpm, 3) > 0 ? chart.InitialBpm : 120.0;
        string safeTitle = (titleOverride ?? chart.SongId).Replace('\r', ' ').Replace('\n', ' ');
        string safeChartName = chart.ChartName.Replace('\r', ' ').Replace('\n', ' ');

        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        sb.AppendLine($"#TITLE {safeTitle} [{safeChartName}]");
        sb.AppendLine($"#SUBTITLE {chart.Game}");
        sb.AppendLine($"#BPM {initialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"#BMSEDITER_PROFILE {profile}");

        var warnings = new List<string>();

        // BPM 변경 테이블 (#BPM01..): 출력 자릿수(0.###)와 같은 단위로 반올림해 부동소수 오차로 같은 BPM이 중복 등록되지 않게 한다
        var bpmIds = new Dictionary<double, string>();
        var emittedBpmChanges = new List<(double Beat, double Bpm)>();
        int droppedBpmChanges = 0;
        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            if (!double.IsFinite(ev.Bpm) || ev.Bpm <= 0 || !double.IsFinite(ev.MeasureBeat))
                continue;
            double key = Math.Round(ev.Bpm, 3);
            if (!double.IsFinite(key) || key <= 0)
                continue;
            if (!bpmIds.ContainsKey(key))
            {
                if (bpmIds.Count >= MaxBpmTableSize)
                {
                    droppedBpmChanges++;
                    continue;
                }
                bpmIds[key] = (bpmIds.Count + 1).ToString("X2", CultureInfo.InvariantCulture);
            }
            // 같은 위치의 BPM 변경이 여러 개면 마지막 값만 유효
            if (emittedBpmChanges.Count > 0 && Math.Abs(emittedBpmChanges[^1].Beat - ev.MeasureBeat) < 1e-9)
                emittedBpmChanges[^1] = (ev.MeasureBeat, key);
            else
                emittedBpmChanges.Add((ev.MeasureBeat, key));
        }
        if (droppedBpmChanges > 0)
            warnings.Add($"BPM 종류가 {MaxBpmTableSize}개를 넘어 BPM 변경 {droppedBpmChanges}개를 출력하지 못했습니다");

        // 0마디보다 앞선 노트가 있으면 마디 단위로 뒤로 밀어 전부 담는다 (오프셋에 반영됨)
        double minBeat = chart.Notes.Count > 0 ? chart.Notes.Where(n => double.IsFinite(n.MeasureBeat)).Select(n => n.MeasureBeat).DefaultIfEmpty(0.0).Min() : 0.0;
        if (chart.BpmEvents.Count > 0)
            minBeat = Math.Min(minBeat, chart.BpmEvents.Where(b => double.IsFinite(b.MeasureBeat)).Select(b => b.MeasureBeat).DefaultIfEmpty(0.0).Min());
        double beatShift = minBeat < 0 ? Math.Ceiling(-minBeat) : 0.0;

        double? offsetMs = ComputeEditorOffsetMs(chart, emittedBpmChanges, beatShift);
        if (offsetMs is { } off && double.IsFinite(off))
        {
            if (Math.Abs(off) > EditorOffsetLimitMs)
            {
                warnings.Add($"오디오 오프셋 {off.ToString("0.#", CultureInfo.InvariantCulture)}ms가 에디터 한계(±60000ms)를 넘어 잘렸습니다");
                off = Math.Clamp(off, -EditorOffsetLimitMs, EditorOffsetLimitMs);
            }
            string offText = off.ToString("0.####", CultureInfo.InvariantCulture);
            if (Math.Abs(off) >= 0.0001 && offText != "0" && offText != "-0")
                sb.AppendLine($"#BMSEDITER_OFFSET {offText}");
        }

        switch (chart.Game)
        {
            case GameKind.Stargazer:
                sb.AppendLine("#WAV01 normal.wav");
                sb.AppendLine("#WAV02 hold_start.wav");
                sb.AppendLine("#WAV03 hold_end.wav");
                break;
            case GameKind.Grc:
                sb.AppendLine("#WAV01 tap.wav");
                sb.AppendLine("#WAV02 hold_start.wav");
                sb.AppendLine("#WAV03 flick.wav");
                sb.AppendLine("#WAV19 hold_end.wav");
                break;
            default: // Startrail
                sb.AppendLine("#WAV01 tap.wav");
                sb.AppendLine("#WAV02 hold_start.wav");
                sb.AppendLine("#WAV03 hold_end.wav");
                sb.AppendLine("#WAV04 gate_start.wav");
                sb.AppendLine("#WAV05 gate_end.wav");
                break;
        }

        foreach (var (bpm, id) in bpmIds.OrderBy(kv => kv.Value, StringComparer.Ordinal))
            sb.AppendLine($"#BPM{id} {bpm.ToString("0.###", CultureInfo.InvariantCulture)}");

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        var grid = new BmsEventGrid();

        foreach (var (beat, bpm) in emittedBpmChanges)
            grid.PlaceTap(beat + beatShift, "08", bpmIds[bpm]);
        int bpmCollisions = grid.MergedCount;

        var gates = new List<ParsedNote>();
        int unknownLaneNotes = 0;
        foreach (var note in chart.Notes)
        {
            if (chart.Game == GameKind.Startrail && note.Kind == NoteKind.Gate)
            {
                gates.Add(note); // 건반 노트를 모두 놓은 뒤 빈 채널에 배치
                continue;
            }
            if (!TryMapChannel(chart.Game, note, out string channel))
            {
                unknownLaneNotes++;
                continue;
            }

            if (note.IsHold)
            {
                (string startCode, string endCode) = chart.Game switch
                {
                    GameKind.Grc => ("02", "19"),
                    _ => ("02", "03")
                };
                grid.PlaceHold(note.MeasureBeat + beatShift, note.EndMeasureBeat + beatShift, channel, startCode, endCode);
            }
            else
            {
                string tapCode = chart.Game switch
                {
                    GameKind.Grc when note.Kind == NoteKind.Flick => "03",
                    _ => "01"
                };
                grid.PlaceTap(note.MeasureBeat + beatShift, channel, tapCode);
            }
        }

        // 게이트 열림/닫힘: 모드는 채널을 가리지 않으므로, 건반 노트와 겹치지 않는 채널을 골라 양쪽 다 제자리에 둔다
        // (앞 게이트가 닫히는 순간 다음 게이트가 열리면 같은 채널에 두어 닫힘 → 열림 순서를 지킨다)
        double lastGateEnd = double.NaN;
        string lastGateChannel = StartrailLane.GateChannels[0];
        foreach (var gate in gates)
        {
            double start = gate.MeasureBeat + beatShift;
            double end = gate.EndMeasureBeat + beatShift;
            string channel = Math.Abs(start - lastGateEnd) < 1.0 / BmsEventGrid.BaseTicks
                ? lastGateChannel
                : StartrailLane.GateChannels.FirstOrDefault(
                    ch => grid.IsVacant(start, ch) && (!gate.IsHold || grid.IsVacant(end, ch)),
                    StartrailLane.GateChannels[0]);
            lastGateEnd = gate.IsHold ? end : double.NaN;
            lastGateChannel = channel;
            if (gate.IsHold)
                grid.PlaceHold(start, end, channel, "04", "05");
            else
                grid.PlaceTap(start, channel, "04");
        }

        if (unknownLaneNotes > 0)
            warnings.Add($"알 수 없는 레인의 노트 {unknownLaneNotes}개를 출력하지 않았습니다");

        grid.AppendLines(sb);

        int mergedNotes = grid.MergedCount - bpmCollisions;
        if (bpmCollisions > 0)
            warnings.Add($"같은 위치의 BPM 변경 {bpmCollisions}개를 출력하지 못했습니다");

        return new BmsExportResult(sb.ToString(), mergedNotes, offsetMs ?? 0.0, warnings);
    }

    /// <summary>
    /// 출력한 #BPM / 마디 계산으로 구한 차트 시각과 파서가 계산한 오디오 시각(TimeSec)의 차이(ms).
    /// bms editer 규칙: 차트 시각 = 오디오 시각 + offset/1000.
    /// 기준점은 첫 BPM 이벤트(없으면 첫 노트)이며, 파서 모델이 일관되면 모든 노트에서 같은 값이 된다.
    /// </summary>
    public static double? ComputeEditorOffsetMs(ParsedChart chart, IReadOnlyList<(double Beat, double Bpm)> emittedBpmChanges, double beatShift)
    {
        double anchorBeat, anchorTimeSec;
        if (chart.BpmEvents.Count > 0)
        {
            anchorBeat = chart.BpmEvents[0].MeasureBeat;
            anchorTimeSec = chart.BpmEvents[0].TimeSec;
        }
        else if (chart.Notes.Count > 0)
        {
            anchorBeat = chart.Notes[0].MeasureBeat;
            anchorTimeSec = chart.Notes[0].TimeSec;
        }
        else
        {
            return null;
        }

        if (!double.IsFinite(anchorBeat) || !double.IsFinite(anchorTimeSec))
            return null;

        double roundedInitial = Math.Round(chart.InitialBpm, 3);
        double initialBpm = double.IsFinite(roundedInitial) && roundedInitial > 0 ? roundedInitial : 120.0;
        double chartSec = ChartSecondsAt(initialBpm, emittedBpmChanges, anchorBeat + beatShift, beatShift);
        return (chartSec - anchorTimeSec) * 1000.0;
    }

    /// <summary>#BPM과 마디(1.0 = 4/4 한 마디) 위치에 놓인 BPM 변경만으로 계산한 차트 시각(초).</summary>
    public static double ChartSecondsAt(double initialBpm, IReadOnlyList<(double Beat, double Bpm)> bpmChanges, double beat, double beatShift = 0.0)
    {
        if (!double.IsFinite(beat)) return 0.0;
        double sec = 0.0;
        double curBeat = 0.0;
        double bpm = double.IsFinite(initialBpm) && initialBpm > 0 ? initialBpm : 120.0;
        foreach (var (changeBeat, changeBpm) in bpmChanges.OrderBy(c => c.Beat))
        {
            if (!double.IsFinite(changeBeat)) continue;
            double b = Math.Max(0, changeBeat + beatShift);
            if (b >= beat) break;
            sec += (b - curBeat) * 240.0 / bpm;
            curBeat = b;
            if (double.IsFinite(changeBpm) && changeBpm > 0) bpm = changeBpm;
        }
        return sec + (beat - curBeat) * 240.0 / bpm;
    }

    private static bool TryMapChannel(GameKind game, ParsedNote note, out string channel)
    {
        string name = note.LaneName;
        switch (game)
        {
            case GameKind.Stargazer:
                // 16=UP, 12=RIGHT, 13=DOWN, 11=LEFT
                if (name.Contains("UP", StringComparison.OrdinalIgnoreCase)) { channel = "16"; return true; }
                if (name.Contains("RIGHT", StringComparison.OrdinalIgnoreCase)) { channel = "12"; return true; }
                if (name.Contains("DOWN", StringComparison.OrdinalIgnoreCase)) { channel = "13"; return true; }
                if (name.Contains("LEFT", StringComparison.OrdinalIgnoreCase)) { channel = "11"; return true; }
                channel = note.LaneIndex switch { 0 => "16", 1 => "13", 2 => "11", _ => "12" };
                return true;

            case GameKind.Startrail:
                channel = StartrailLane.KeyChannel(name) ?? "";
                return channel.Length > 0;

            case GameKind.Grc:
                // GRC2 규격: 왼쪽 3레인(16, 11, 12) / 오른쪽 3레인(14, 15, 18) — 13번 미사용
                channel = note.LaneIndex switch
                {
                    0 => "16",
                    1 => "11",
                    2 or 3 => "12",
                    4 => "14",
                    5 => "15",
                    _ => "18"
                };
                return true;

            default:
                channel = "11";
                return true;
        }
    }
}

/// <summary>
/// BMS 출력 결과. <see cref="MergedNotes"/>는 같은 칸에 겹쳐 합쳐진 노트 수,
/// <see cref="Warnings"/>는 그 밖의 경고(BPM 테이블 초과 등).
/// </summary>
public sealed record BmsExportResult(
    string Text,
    int MergedNotes,
    double OffsetMs,
    IReadOnlyList<string> Warnings
)
{
    public string WarningText => FormatWarnings(MergedNotes, Warnings);

    public static string FormatWarnings(int mergedNotes, IEnumerable<string> warnings)
    {
        var parts = new List<string>();
        if (mergedNotes > 0)
            parts.Add($"{mergedNotes}개 노트가 겹쳐 합쳐졌습니다");
        parts.AddRange(warnings.Distinct());
        return string.Join(" / ", parts);
    }
}
