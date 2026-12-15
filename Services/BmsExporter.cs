using System.Globalization;
using System.Text;
using RhythmBmsViewer.Core.Models;

namespace RhythmBmsViewer.Core.Services;

/// <summary>
/// ParsedChart를 사용자 BMS 에디터(bms editer) 호환 규격(.bms)으로 재구성한다.
/// - #BMSEDITER_PROFILE (startrail / stargazer / gunvolt) 헤더 포함
/// - 에디터 지원 채널(16, 11, 12, 13, 14, 15, 18) 및 게임별 홀드 시작/끝 키음 코드 사용
/// </summary>
public static class BmsExporter
{
    private const int TicksPerMeasure = 192;

    public static string ToBms(ParsedChart chart, string? titleOverride = null)
    {
        string profile = chart.Game switch
        {
            GameKind.Startrail => "startrail",
            GameKind.Stargazer => "stargazer",
            GameKind.Grc => "gunvolt",
            _ => "startrail"
        };

        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        sb.AppendLine($"#TITLE {titleOverride ?? chart.SongId} [{chart.ChartName}]");
        sb.AppendLine($"#SUBTITLE {chart.Game}");
        sb.AppendLine($"#BPM {chart.InitialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"#BMSEDITER_PROFILE {profile}");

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

        // BPM 변경 테이블 (#BPM01..)
        var bpmIds = new Dictionary<double, string>();
        int nextBpmIdx = 1;
        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            if (bpmIds.ContainsKey(ev.Bpm)) continue;
            string id = nextBpmIdx.ToString("X2");
            bpmIds[ev.Bpm] = id;
            sb.AppendLine($"#BPM{id} {ev.Bpm.ToString("0.###", CultureInfo.InvariantCulture)}");
            nextBpmIdx++;
            if (nextBpmIdx > 255) break;
        }

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        var eventsByMeasure = new SortedDictionary<(int Measure, string Channel), string[]>();

        void PlaceEvent(double beat, string channel, string code)
        {
            if (beat < 0) beat = 0;
            int measure = (int)Math.Floor(beat);
            int tick = (int)Math.Round((beat - measure) * TicksPerMeasure);
            if (tick >= TicksPerMeasure)
            {
                measure++;
                tick -= TicksPerMeasure;
            }
            var key = (measure, channel);
            if (!eventsByMeasure.TryGetValue(key, out var arr))
            {
                arr = new string[TicksPerMeasure];
                Array.Fill(arr, "00");
                eventsByMeasure[key] = arr;
            }
            arr[tick] = code;
        }

        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            if (bpmIds.TryGetValue(ev.Bpm, out var id))
                PlaceEvent(ev.MeasureBeat, "08", id);
        }

        foreach (var note in chart.Notes)
        {
            if (!TryMapChannel(chart.Game, note, out string channel))
                continue;

            if (note.IsHold)
            {
                (string startCode, string endCode) = chart.Game switch
                {
                    GameKind.Grc => ("02", "19"),
                    GameKind.Startrail when note.Kind == NoteKind.Gate => ("04", "05"),
                    _ => ("02", "03")
                };
                PlaceEvent(note.MeasureBeat, channel, startCode);
                PlaceEvent(note.EndMeasureBeat, channel, endCode);
            }
            else
            {
                string tapCode = chart.Game switch
                {
                    GameKind.Grc when note.Kind == NoteKind.Flick => "03",
                    GameKind.Startrail when note.Kind == NoteKind.Gate => "04",
                    _ => "01"
                };
                PlaceEvent(note.MeasureBeat, channel, tapCode);
            }
        }

        foreach (var ((measure, channel), arr) in eventsByMeasure)
        {
            int step = GcdAll(arr);
            sb.Append($"#{measure:D3}{channel}:");
            for (int i = 0; i < TicksPerMeasure; i += step)
                sb.Append(arr[i]);
            sb.AppendLine();
        }

        return sb.ToString();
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
                if (name.Contains("GateMarker", StringComparison.OrdinalIgnoreCase))
                {
                    channel = "";
                    return false;
                }
                if (name.Contains("LL", StringComparison.OrdinalIgnoreCase)) { channel = "11"; return true; }
                if (name.Contains("LT", StringComparison.OrdinalIgnoreCase)) { channel = "12"; return true; }
                if (name.Contains("_L", StringComparison.OrdinalIgnoreCase)) { channel = "12"; return true; }
                if (name.Contains("GATE", StringComparison.OrdinalIgnoreCase)) { channel = "13"; return true; }
                if (name.Contains("RT", StringComparison.OrdinalIgnoreCase)) { channel = "14"; return true; }
                if (name.Contains("_RR", StringComparison.OrdinalIgnoreCase)) { channel = "18"; return true; }
                if (name.Contains("_R", StringComparison.OrdinalIgnoreCase)) { channel = "15"; return true; }
                string[] stChannels = ["16", "11", "12", "13", "14", "15", "18"];
                channel = stChannels[Math.Clamp(note.LaneIndex, 0, stChannels.Length - 1)];
                return true;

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

    private static int GcdAll(string[] arr)
    {
        int g = TicksPerMeasure;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != "00")
                g = Gcd(g, i);
        }
        return Math.Max(1, g);
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
