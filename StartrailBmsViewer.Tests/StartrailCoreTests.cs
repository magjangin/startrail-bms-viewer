using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Parsers;
using RhythmBmsViewer.Core.Services;
using Xunit;

namespace StartrailBmsViewer.Tests;

public sealed class StartrailCoreTests
{
    [Fact]
    public void LyrebirdDecrypter_DetectsPlaintextAsNotEncrypted()
    {
        Assert.False(LyrebirdDecrypter.LooksEncrypted("#MKV::10000\nBPM=150"));
    }

    [Fact]
    public void LyrebirdDecrypter_RoundTripsEncryptedPayloadIncludingBom()
    {
        const string plain = "#MKV::10000\n#TPO::VAL:250\n#ARB::BPM:150/LEN:[192,48]\n";
        var reversed = plain.ToCharArray();
        Array.Reverse(reversed);
        string encoded = string.Join('X', reversed.Select(c => ((int)c).ToString())) + "X";
        int pad = (8 - encoded.Length % 8) % 8;
        encoded += new string('F', pad);
        var chars = encoded.ToCharArray();
        for (int i = 0; i + 8 <= chars.Length; i += 8)
            Array.Reverse(chars, i, 8);
        string raw = "\uFEFF" + new string(chars);

        Assert.True(LyrebirdDecrypter.LooksEncrypted(raw));
        Assert.Equal(plain, LyrebirdDecrypter.Decrypt(raw));
    }

    [Fact]
    public void ParsedChart_CountsTapAndHoldAndExportsBms()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 0.0, 0.0, 0.0, 0, "Lane1", NoteKind.Tap),
            new(0.5, 1.5, 0.25, 0.75, 3, "Lane4", NoteKind.Hold)
        };
        var bpms = new List<BpmEvent> { new(0.0, 0.0, 175.0) };
        var chart = new ParsedChart(
            GameKind.Startrail,
            "st_001",
            "10_V",
            175.0,
            2.0,
            ["Lane1", "Lane2", "Lane3", "Lane4"],
            notes,
            bpms,
            "raw");

        Assert.Equal(1, chart.TapCount);
        Assert.Equal(1, chart.HoldCount);

        var bms = BmsExporter.ToBms(chart, "STARTRAIL Test");
        Assert.Contains("#TITLE STARTRAIL Test", bms);
        Assert.Contains("#BPM 175", bms);
    }
}
