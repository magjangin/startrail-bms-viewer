namespace RhythmBmsViewer.Core.Models;

public enum GameKind
{
    Stargazer,
    Startrail,
    Grc
}

public enum NoteKind
{
    Tap,
    Hold,
    Gate,
    Flick
}

public sealed record SongEntry(
    GameKind Game,
    string Id,
    string Title,
    string BundlePath,
    IReadOnlyList<ChartSlot> Charts,
    string? CoverBundlePath = null,
    string? CoverAssetName = null,
    string? AudioBankPath = null,
    string? AudioBundlePath = null,
    string? AudioAssetName = null
)
{
    public string DisplayName => $"{Title} ({Charts.Count}개 차트)";
}

public sealed record ChartSlot(
    string Name,
    string BundlePath,
    string? MusicDataBundlePath = null
);

public sealed record BpmEvent(
    double TimeSec,
    double MeasureBeat,
    double Bpm
);

public sealed record ParsedNote(
    double TimeSec,
    double EndTimeSec,
    double MeasureBeat,
    double EndMeasureBeat,
    int LaneIndex,
    string LaneName,
    NoteKind Kind
)
{
    public bool IsHold => EndTimeSec > TimeSec + 0.001;
}

public sealed record ParsedChart(
    GameKind Game,
    string SongId,
    string ChartName,
    double InitialBpm,
    double DurationSec,
    IReadOnlyList<string> LaneNames,
    IReadOnlyList<ParsedNote> Notes,
    IReadOnlyList<BpmEvent> BpmEvents,
    string RawPreviewText
)
{
    public int TapCount => Notes.Count(n => !n.IsHold);
    public int HoldCount => Notes.Count(n => n.IsHold);
}
