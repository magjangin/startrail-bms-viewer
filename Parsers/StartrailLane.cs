namespace RhythmBmsViewer.Core.Parsers;

public enum StartrailLaneRole
{
    /// <summary>모르는 이름. BMS로 내보내지 않고 경고로 알린다.</summary>
    Unknown,
    /// <summary>플레이어가 치는 건반 (LL, L, R, RR, LT, RT, GATE)</summary>
    Key,
    /// <summary>게이트 열림/닫힘 (GateMarker, 게임의 OPEN 레인)</summary>
    GateOpen,
    /// <summary>마디선·연출 마커. 노트가 아니다.</summary>
    Decoration
}

/// <summary>
/// STARTRAIL 채보의 레인 이름(LID)을 역할과 sxtg2 채널로 바꾼다.
/// 근거: 게임 RhythmGame.LaneIndex(LL=0, L=1, R=2, RR=3, LT=4, RT=5, GATE=6, OPEN=9)와
/// sxtg2 BmsParser.LaneMapping(16→0, 11→1, 12→2, 13→3, 14→4, 15→5, 18→6).
/// 이름은 반드시 통째로 비교한다. 부분 일치로 찾으면 "Lane_BAR_LINE"이 "_L"에 걸려 마디선이 노트가 된다.
/// </summary>
public static class StartrailLane
{
    private const string Prefix = "LANE_";

    /// <summary>게이트 열림/닫힘(04/05)을 놓을 채널 순서. 모드는 채널과 무관하게 OPEN 레인으로 모은다.</summary>
    public static readonly IReadOnlyList<string> GateChannels = ["18", "16", "11", "12", "13", "14", "15"];

    public static StartrailLaneRole RoleOf(string laneName)
    {
        string name = Normalize(laneName);
        if (name == "GATEMARKER") return StartrailLaneRole.GateOpen;
        if (name == "BAR_LINE" || name.StartsWith("EFFECT", StringComparison.Ordinal)) return StartrailLaneRole.Decoration;
        return ChannelOf(name) is null ? StartrailLaneRole.Unknown : StartrailLaneRole.Key;
    }

    /// <summary>건반 레인의 BMS 채널. 건반이 아니면 null.</summary>
    public static string? KeyChannel(string laneName) => ChannelOf(Normalize(laneName));

    private static string? ChannelOf(string name) => name switch
    {
        "LL" => "16",
        "L" => "11",
        "R" => "12",
        "RR" => "13",
        "LT" => "14",
        "RT" => "15",
        "GATE" => "18",
        _ => null
    };

    private static string Normalize(string laneName)
    {
        string name = laneName.Trim().ToUpperInvariant();
        return name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : name;
    }
}
