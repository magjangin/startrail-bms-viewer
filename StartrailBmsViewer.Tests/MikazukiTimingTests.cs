using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Parsers;
using Xunit;

namespace StartrailBmsViewer.Tests;

/// <summary>구간(#ARB)과 노트 위치·시각 규칙. Rust판 mikazuki_parser.rs의 timing_* 시험과 같은 값을 쓴다.</summary>
public sealed class MikazukiTimingTests
{
    private static ParsedChart Parse(params string[] body) =>
        MikazukiParser.Parse(GameKind.Startrail, "st", "10", "#MKV::10000\n#LNE::UID:L2/LID:Lane_LL\n" + string.Join('\n', body));

    private static string Tap(string val) => $"#NOT::PTR:L2/VAL:[{val}]/LNK:0";

    [Fact]
    public void NotesPastTheirAreaFollowTheFollowingBpm()
    {
        // succubus 15_L: 노트를 모두 첫 구간에 적고, 구간은 뒤에 따로 둔다
        var chart = Parse("#ARB::BPM:120/LEN:[4,1]", Tap("0,1"), Tap("6,1"), Tap("9,1"), "#ARB::BPM:60/LEN:[4,1]", "#ARB::BPM:120/LEN:[8,1]");
        Assert.Equal([0.0, 4.0, 6.5], chart.Notes.Select(n => n.TimeSec).ToArray());
        Assert.Equal([0.0, 1.5, 2.25], chart.Notes.Select(n => n.MeasureBeat).ToArray());
        Assert.Equal([0.0, 1.0, 2.0], chart.BpmEvents.Select(e => e.MeasureBeat).ToArray());
    }

    [Fact]
    public void ZeroLengthAreasTakeNoTime()
    {
        var chart = Parse("#ARB::BPM:120/LEN:[4,1]", Tap("0,1"), "#ARB::BPM:999/LEN:[0,1]", "#ARB::BPM:60/LEN:[4,1]", Tap("0,1"), Tap("1,1"), "#ARB::BPM:30/LEN:[0,1]");
        Assert.Equal([0.0, 2.0, 3.0], chart.Notes.Select(n => n.TimeSec).ToArray());
        Assert.Equal([120.0, 60.0], chart.BpmEvents.Select(e => e.Bpm).ToArray());
    }

    [Fact]
    public void NegativeAreaMovesTheClockLikeTheGame()
    {
        var chart = Parse("#ARB::BPM:120/LEN:[0,1]", Tap("0,1"), Tap("1,1"), "#ARB::BPM:60/LEN:[-4,1]", "#ARB::BPM:120/LEN:[4,1]", "#ARB::BPM:60/LEN:[4,1]");
        Assert.Equal([-2.0, -1.0], chart.Notes.Select(n => n.TimeSec).ToArray());
        Assert.Equal(60.0, chart.InitialBpm);
    }

    [Fact]
    public void BrokenTempoIsBorrowedFromAnotherDifficulty()
    {
        const string head = "#MKV::10000\n#LNE::UID:L2/LID:Lane_LL\n";
        string broken = head + "#ARB::BPM:120/LEN:[0,1]\r\n" + Tap("2,1") + "\r\n" + Tap("6,1") + "\r\n#ARB::BPM:60/LEN:[-4,1]\r\n#ARB::BPM:60/LEN:[8,1]\r\n";
        string sibling = head + "#ARB::BPM:120/LEN:[4,1]\n" + Tap("1,1") + "\n#ARB::BPM:60/LEN:[8,1]\n";
        Assert.True(MikazukiParser.HasBrokenTempo(broken));
        Assert.False(MikazukiParser.HasBrokenTempo(sibling));

        var chart = MikazukiParser.Parse(GameKind.Startrail, "st", "17", MikazukiParser.BorrowTempo(broken, sibling));
        Assert.Equal([1.0, 4.0], chart.Notes.Select(n => n.TimeSec).ToArray());
        Assert.Equal([120.0, 60.0], chart.BpmEvents.Select(e => e.Bpm).ToArray());
    }
}
