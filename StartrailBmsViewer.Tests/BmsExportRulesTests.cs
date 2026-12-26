using System.Globalization;
using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Parsers;
using RhythmBmsViewer.Core.Services;
using Xunit;

namespace StartrailBmsViewer.Tests;

public sealed class BmsExportRulesTests
{
    private const string MikazukiWithOffset = """
        #MKV::10000
        #TPO::VAL:1500
        #LNE::UID:a/LID:LL
        #LNE::UID:b/LID:RT
        #ARB::BPM:120/LEN:[192,48]
        #NOT::PTR:a/VAL:[0,1]/LNK:0
        #NOT::PTR:b/VAL:[2,1]/LNK:0
        #ARB::BPM:150/LEN:[192,48]
        #NOT::PTR:a/VAL:[1,1]/LNK:0
        #NOT::PTR:b/VAL:[3,2]/LNK:0
        """;

    [Fact]
    public void Export_WritesNegativeTpoAsEditorOffset_AndOffsetIsConstantForEveryNote()
    {
        var chart = MikazukiParser.Parse(GameKind.Startrail, "st", "07_S", MikazukiWithOffset);
        var result = BmsExporter.Export(chart);

        Assert.Contains("#BMSEDITER_OFFSET -1500" + Environment.NewLine, result.Text);
        Assert.Equal(-1500.0, result.OffsetMs, 6);

        var changes = chart.BpmEvents.Skip(1).Select(b => (b.MeasureBeat, b.Bpm)).ToList();
        foreach (var note in chart.Notes)
        {
            double chartSec = BmsExporter.ChartSecondsAt(chart.InitialBpm, changes, note.MeasureBeat);
            Assert.Equal(result.OffsetMs / 1000.0, chartSec - note.TimeSec, 6);
        }
    }

    [Fact]
    public void Export_OmitsOffsetLineWhenZero()
    {
        var chart = MikazukiParser.Parse(GameKind.Startrail, "st", "07_S", MikazukiWithOffset.Replace("#TPO::VAL:1500", "#TPO::VAL:0"));
        Assert.DoesNotContain("#BMSEDITER_OFFSET", BmsExporter.ToBms(chart));
    }

    [Fact]
    public void Export_KeepsHoldEndWhenNextHoldStartsOnSameTick()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 1.0, 0.0, 0.5, 0, "LL", NoteKind.Hold),
            new(1.0, 2.0, 0.5, 1.0, 0, "LL", NoteKind.Hold)
        };
        var result = BmsExporter.Export(Chart(notes));
        var events = BmsTestReader.Events(result.Text, "16");

        Assert.Equal(0, result.MergedNotes);
        Assert.Equal(["02", "03", "02", "03"], events.Select(e => e.Code).ToArray());
        Assert.Equal(0.5, events[1].Beat, 6);                       // 첫 홀드 끝은 제자리
        Assert.InRange(events[2].Beat - 0.5, 1e-9, 1.0 / 768 + 1e-9); // 다음 시작은 1/768마디 뒤
        Assert.Equal(1.0, events[3].Beat, 6);
    }

    [Fact]
    public void Export_KeepsSimultaneousNotesAndReportsOnlyWhatDoesNotFit()
    {
        ParsedNote tap = new(0.5, 0.5, 0.25, 0.25, 0, "LL", NoteKind.Tap);
        Assert.Equal(0, BmsExporter.Export(Chart([tap, tap])).MergedNotes); // 두 번째는 1/768마디 옆 칸

        var result = BmsExporter.Export(Chart([tap, tap, tap, tap]));
        Assert.Equal(1, result.MergedNotes);
        Assert.Contains("1개 노트가 겹쳐 합쳐졌습니다", result.WarningText);
        Assert.Equal(3, BmsTestReader.Events(result.Text, "16").Count);
    }

    [Fact]
    public void Export_SeparatesDistinctTimesThatRoundToSameTick()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 0.0, 0.0, 0.0, 0, "LL", NoteKind.Tap),
            new(0.001, 0.001, 0.002, 0.002, 0, "LL", NoteKind.Tap)
        };
        var result = BmsExporter.Export(Chart(notes));

        Assert.Equal(0, result.MergedNotes);
        var events = BmsTestReader.Events(result.Text, "16");
        Assert.Equal(2, events.Count);
        Assert.Equal(0.002, events[1].Beat, 2);
    }

    [Fact]
    public void Export_OutputIsUnchangedOnBaseGridWhenNothingCollides()
    {
        var notes = new List<ParsedNote> { new(0.0, 0.0, 0.25, 0.25, 0, "LL", NoteKind.Tap) };
        Assert.Contains("#00016:00010000" + Environment.NewLine, BmsExporter.ToBms(Chart(notes)));
    }

    [Fact]
    public void Parse_KeepsGateKindForClosedAndUnclosedGateHolds()
    {
        const string text = """
            #MKV::10000
            #LNE::UID:g/LID:GateMarker
            #LNE::UID:h/LID:LL
            #ARB::BPM:120/LEN:[192,48]
            #NOT::PTR:g/VAL:[0,1]/LNK:1
            #NOT::PTR:g/VAL:[2,1]/LNK:2
            #NOT::PTR:h/VAL:[0,1]/LNK:1
            #NOT::PTR:h/VAL:[2,1]/LNK:2
            #NOT::PTR:g/VAL:[3,1]/LNK:1
            """;
        var chart = MikazukiParser.Parse(GameKind.Startrail, "st", "10_V", text);

        var gateHold = Assert.Single(chart.Notes, n => n.LaneName == "GateMarker" && n.IsHold);
        Assert.Equal(NoteKind.Gate, gateHold.Kind);
        var unclosedGate = Assert.Single(chart.Notes, n => n.LaneName == "GateMarker" && !n.IsHold);
        Assert.Equal(NoteKind.Gate, unclosedGate.Kind);
        Assert.Equal(NoteKind.Hold, Assert.Single(chart.Notes, n => n.LaneName == "LL").Kind);

        var gateEvents = BmsTestReader.Events(BmsExporter.ToBms(chart), "18");
        Assert.Equal(["04", "05", "04"], gateEvents.Select(e => e.Code).ToArray());
        Assert.Equal(["02", "03"], BmsTestReader.Events(BmsExporter.ToBms(chart), "16").Select(e => e.Code).ToArray());
    }

    [Theory]
    [InlineData("a<b>c:d\"e/f\\g|h?i*j", "a_b_c_d_e_f_g_h_i_j")]
    [InlineData("name. . ", "name")]
    [InlineData("CON", "_CON")]
    [InlineData("com1.bms", "_com1.bms")]
    [InlineData("LPT9", "_LPT9")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("conout$.bms", "_conout$.bms")]
    [InlineData("bad\u007fname", "bad_name")]
    [InlineData("   ", "fallback")]
    [InlineData(null, "fallback")]
    [InlineData("COM10", "COM10")]
    public void Sanitize_ProducesWindowsSafeNames(string? input, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(input, "fallback"));
    }

    [Fact]
    public void MakeUniqueFileName_AppendsCounterCaseInsensitively()
    {
        var used = FileNameSanitizer.CreateNameSet();
        Assert.Equal("Hard.bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
        Assert.Equal("hard (2).bms", FileNameSanitizer.MakeUniqueFileName("hard", ".bms", used));
        Assert.Equal("Hard (3).bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
    }

    [Fact]
    public void Parse_GuardsNonFiniteNumbers_TokenBoundaries_AndRepeatedHoldStart()
    {
        const string text = """
            #MKV::10000
            #TPO::VAL:NaN
            #LNE::UID:a/LID:LL
            #ARB::SUBBPM:999/BPM:Infinity/LEN:[192,48]
            #ARB::SUBBPM:999/BPM:120/LEN:[192,48]
            #NOT::PTR:a/VAL:[0,1]/LNK:1
            #NOT::PTR:a/VAL:[1,1]/LNK:1
            #NOT::PTR:a/VAL:[2,1]/LNK:2
            #NOT::PTR:a/VAL:[3,0]/LNK:0
            """;
        var chart = MikazukiParser.Parse(GameKind.Startrail, "st", "08_S", text);

        Assert.Equal(120.0, chart.InitialBpm);
        Assert.Equal(2, chart.Notes.Count);
        Assert.False(chart.Notes[0].IsHold);
        Assert.Equal(NoteKind.Tap, chart.Notes[0].Kind);
        Assert.True(chart.Notes[1].IsHold);
        Assert.All(chart.Notes, n =>
        {
            Assert.True(double.IsFinite(n.TimeSec));
            Assert.True(double.IsFinite(n.MeasureBeat));
        });
    }

    [Fact]
    public void Export_GuardsNonFiniteValuesAndTitleNewlines()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 0.0, double.NaN, double.NaN, 0, "LL", NoteKind.Tap),
            new(0.0, 0.0, double.PositiveInfinity, double.PositiveInfinity, 0, "LL", NoteKind.Tap),
            new(0.0, 0.0, 0.25, 0.25, 0, "LL", NoteKind.Tap)
        };
        var chart = new ParsedChart(
            GameKind.Startrail, "st", "07\nS", double.NaN, 1.0, ["LL"], notes,
            [new BpmEvent(0.0, 0.0, double.PositiveInfinity), new BpmEvent(0.5, 0.25, double.NaN)],
            "raw");

        var result = BmsExporter.Export(chart, "Title\r\nInjected");

        Assert.Contains("#TITLE Title  Injected [07 S]" + Environment.NewLine, result.Text);
        Assert.Contains("#BPM 120" + Environment.NewLine, result.Text);
        Assert.DoesNotContain("NaN", result.Text);
        Assert.DoesNotContain("Infinity", result.Text);
        Assert.Equal(2, result.MergedNotes);
        Assert.Single(BmsTestReader.Events(result.Text, "16"));
    }

    [Fact]
    public void Sanitize_DoesNotSplitSurrogatePairAtMaxLength()
    {
        string input = new string('a', 119) + "🎵";
        string sanitized = FileNameSanitizer.Sanitize(input);

        Assert.Equal(119, sanitized.Length);
        Assert.False(char.IsHighSurrogate(sanitized[^1]));
    }

    private static ParsedChart Chart(IReadOnlyList<ParsedNote> notes) => new(
        GameKind.Startrail, "st", "07_S", 120.0, 2.0, ["LL", "RT"], notes,
        [new BpmEvent(0.0, 0.0, 120.0)], "raw");
}

internal static class BmsTestReader
{
    public static List<(double Beat, string Code)> Events(string bms, string channel)
    {
        var list = new List<(double Beat, string Code)>();
        foreach (var raw in bms.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length < 8 || line[0] != '#' || line[6] != ':' || line.Substring(4, 2) != channel) continue;
            if (!int.TryParse(line.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out int measure)) continue;
            string data = line[7..];
            int count = data.Length / 2;
            for (int i = 0; i < count; i++)
            {
                string code = data.Substring(i * 2, 2);
                if (code != "00")
                    list.Add((measure + (double)i / count, code));
            }
        }
        return list.OrderBy(e => e.Beat).ToList();
    }
}
