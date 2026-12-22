using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Parsers;
using RhythmBmsViewer.Core.Services;
using Xunit;

namespace StartrailBmsViewer.Tests;

public sealed class StartrailLaneTests
{
    // 게임 LaneIndex(LL, L, R, RR, LT, RT, GATE = 0..6) ↔ sxtg2 LaneMapping(16, 11, 12, 13, 14, 15, 18 = 0..6)
    [Theory]
    [InlineData("Lane_LL", "16")]
    [InlineData("Lane_L", "11")]
    [InlineData("Lane_R", "12")]
    [InlineData("Lane_RR", "13")]
    [InlineData("Lane_LT", "14")]
    [InlineData("Lane_RT", "15")]
    [InlineData("Lane_GATE", "18")]
    [InlineData("Lane_Gate", "18")]
    [InlineData("LL", "16")]
    public void KeyChannel_FollowsGameLaneIndexAndModMapping(string lane, string channel)
    {
        Assert.Equal(StartrailLaneRole.Key, StartrailLane.RoleOf(lane));
        Assert.Equal(channel, StartrailLane.KeyChannel(lane));
    }

    [Theory]
    [InlineData("Lane_BAR_LINE", StartrailLaneRole.Decoration)]
    [InlineData("Lane_EFFECT", StartrailLaneRole.Decoration)]
    [InlineData("Lane_EFFECT2", StartrailLaneRole.Decoration)]
    [InlineData("GateMarker", StartrailLaneRole.GateOpen)]
    [InlineData("Lane_NEW", StartrailLaneRole.Unknown)]
    public void NonKeyLanes_HaveNoChannel(string lane, StartrailLaneRole role)
    {
        Assert.Equal(role, StartrailLane.RoleOf(lane));
        Assert.Null(StartrailLane.KeyChannel(lane));
    }

    // 실제 채보(414perspeed 등)의 레인 구성을 줄인 것
    private const string Chart = """
        #MKV::10000
        #TPO::VAL:0
        #LNE::UID:L0/LID:GateMarker/TAG:Gate Open
        #LNE::UID:L2/LID:Lane_LL/TAG:Lane LL
        #LNE::UID:L3/LID:Lane_L/TAG:Lane L
        #LNE::UID:L4/LID:Lane_LT/TAG:Lane LT
        #LNE::UID:L5/LID:Lane_Gate/TAG:Lane Gate
        #LNE::UID:L6/LID:Lane_RT/TAG:Lane RT
        #LNE::UID:L7/LID:Lane_R/TAG:Lane R
        #LNE::UID:L8/LID:Lane_RR/TAG:Lane RR
        #LNE::UID:L10/LID:Lane_BAR_LINE/TAG:Bar Line
        #LNE::UID:L11/LID:Lane_EFFECT/TAG:Lane Effect
        #ARB::BPM:120/LEN:[192,48]
        #NOT::PTR:L10/VAL:[0,1]/LNK:0
        #NOT::PTR:L11/VAL:[0,1]/LNK:0
        #NOT::PTR:L3/VAL:[0,1]/LNK:0
        #NOT::PTR:L4/VAL:[0,1]/LNK:0
        #NOT::PTR:L0/VAL:[0,1]/LNK:1
        #NOT::PTR:L5/VAL:[0,1]/LNK:0
        #NOT::PTR:L5/VAL:[1,1]/LNK:1
        #NOT::PTR:L5/VAL:[2,1]/LNK:2
        #NOT::PTR:L0/VAL:[3,1]/LNK:2
        #ARB::BPM:120/LEN:[192,48]
        #NOT::PTR:L10/VAL:[0,1]/LNK:0
        """;

    [Fact]
    public void Export_DropsBarLinesAndKeepsGateOpenApartFromGateKey()
    {
        var parsed = MikazukiParser.Parse(GameKind.Startrail, "st", "12", Chart);
        Assert.Equal(5, parsed.Notes.Count); // L, LT, GATE 탭·홀드, 게이트 열림. 마디선·연출은 노트가 아님
        Assert.Equal(1, parsed.Notes.Count(n => n.Kind == NoteKind.Gate));
        Assert.Equal(2.0, parsed.DurationSec, 6); // 마지막 마디선까지가 곡 길이

        var result = BmsExporter.Export(parsed);
        Assert.Equal(0, result.MergedNotes);
        string[] Codes(string channel) => BmsTestReader.Events(result.Text, channel).Select(e => e.Code).ToArray();
        Assert.Equal(["01"], Codes("11"));
        Assert.Equal(["01"], Codes("14"));
        Assert.Equal(["01", "02", "03"], Codes("18"));
        Assert.Equal(["04", "05"], Codes("16")); // 18은 같은 순간 건반 노트가 있어 빈 채널로
        Assert.Equal(0.0, BmsTestReader.Events(result.Text, "16")[0].Beat, 9);
    }

    [Fact]
    public void Export_KeepsChainedGatesOnOneChannelSoCloseComesBeforeOpen()
    {
        var parsed = MikazukiParser.Parse(GameKind.Startrail, "st", "12", """
            #LNE::UID:g/LID:GateMarker
            #ARB::BPM:120/LEN:[192,48]
            #NOT::PTR:g/VAL:[0,1]/LNK:1
            #NOT::PTR:g/VAL:[2,1]/LNK:2
            #NOT::PTR:g/VAL:[2,1]/LNK:1
            #NOT::PTR:g/VAL:[3,1]/LNK:2
            """);
        var events = BmsTestReader.Events(BmsExporter.ToBms(parsed), "18");
        Assert.Equal(["04", "05", "04", "05"], events.Select(e => e.Code).ToArray());
        Assert.Equal(0.5, events[1].Beat, 9);
    }

    [Fact]
    public void Export_WarnsAboutUnknownLaneInsteadOfGuessing()
    {
        var parsed = MikazukiParser.Parse(GameKind.Startrail, "st", "12", """
            #LNE::UID:a/LID:Lane_LL_NEW
            #ARB::BPM:120/LEN:[192,48]
            #NOT::PTR:a/VAL:[0,1]/LNK:0
            """);
        var result = BmsExporter.Export(parsed);
        Assert.Contains("알 수 없는 레인의 노트 1개", result.WarningText);
        Assert.DoesNotContain("#00016:", result.Text);
    }
}
