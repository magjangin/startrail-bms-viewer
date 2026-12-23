using RhythmBmsViewer.Core.Services;
using Xunit;

namespace StartrailBmsViewer.Tests;

public sealed class StartrailTitlesTests
{
    [Fact]
    public void ParseCsv_KeepsQuotedCommasNewlinesAndQuotes()
    {
        var rows = StartrailTitles.ParseCsv("1,\"a, \"\"b\"\"\nc\",d\r\n2,,e").ToList();

        Assert.Equal(2, rows.Count);
        Assert.Equal(["1", "a, \"b\"\nc", "d"], rows[0]);
        Assert.Equal(["2", "", "e"], rows[1]);
    }

    [Fact]
    public void AddTracks_ReadsTitleComposerAndLevels()
    {
        var titles = new Dictionary<string, SongTitle>();
        StartrailTitles.AddTracks("No,ID,Level_STD,Level_LITE,DisplayName,DisplayName_EN,Composer\n1,comet,03/07/11/15,1/2,\"혜성, 하나\",Comet,작곡가\n설명,x,,,무시,,\n2,empty,,,,,", titles);

        Assert.Equal(new SongTitle("혜성, 하나", "작곡가", "3 / 7 / 11 / 15"), Assert.Single(titles).Value);
        Assert.True(titles.ContainsKey("comet"));
    }

    [Fact]
    public void AddItemNames_OnlyFillsMissingSongs()
    {
        var titles = new Dictionary<string, SongTitle> { ["comet"] = new("혜성", "작곡가", "1") };
        StartrailTitles.AddItemNames("comet_icon_0,다른 이름 아이콘 A,x,y\nnova_icon_0,신성 아이콘 A,x,y\nnova_icon_1,신성 아이콘 B,x,y\nplain_icon_0,그냥 아이콘,x,y", titles);

        Assert.Equal("혜성", titles["comet"].Title);
        Assert.Equal(new SongTitle("신성", null, null), titles["nova"]);
        Assert.Equal("그냥", titles["plain"].Title);
        Assert.Equal(3, titles.Count);
    }
}
