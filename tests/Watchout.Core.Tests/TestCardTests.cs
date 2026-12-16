using Watchout.Core.Models;
using Watchout.Core.Stage;
using Xunit;

namespace Watchout.Core.Tests;

public class TestCardTests
{
    static Display Disp(string id, double x, int channel) => new()
    {
        Id = id, Name = id, X = x, Y = 0, Width = 1920, Height = 1080, Channel = channel, Enabled = true,
    };

    [Fact]
    public void MediaMatchesWallSize()
    {
        var media = TestCard.Media([Disp("a", 0, 1), Disp("b", 1920, 2)]);
        Assert.Equal(3840, media.Width);
        Assert.Equal(1080, media.Height);
        Assert.Equal(AssetKind.Procedural, media.Kind);
        Assert.Equal(TestCard.Url, media.Url);
    }

    [Fact]
    public void TilesSplitTheCardPerDisplay()
    {
        var tiles = TestCard.Tiles([Disp("a", 0, 1), Disp("b", 1920, 2)], new StageRect(0, 0, 3840, 1080), 3840, 1080);
        Assert.Equal(2, tiles.Count);
        Assert.Equal(0, tiles[0].X);
        Assert.Equal(1920, tiles[1].X);
        Assert.Equal(2, tiles[1].Channel);
    }

    [Fact]
    public void TilesFollowTheCueWhenItIsMovedAndScaled()
    {
        var tiles = TestCard.Tiles([Disp("a", 0, 1), Disp("b", 1920, 2)], new StageRect(1920, 0, 7680, 2160), 3840, 1080);
        var only = Assert.Single(tiles);
        Assert.Equal("b", only.DisplayId);
        Assert.Equal(0, only.X);
        Assert.Equal(960, only.W);
    }

    [Fact]
    public void DisabledDisplaysAreSkipped()
    {
        var off = Disp("b", 1920, 2);
        off.Enabled = false;
        Assert.Single(TestCard.Tiles([Disp("a", 0, 1), off], new StageRect(0, 0, 3840, 1080), 3840, 1080));
    }

    [Fact]
    public void SweepBouncesAcrossTheWholeCard()
    {
        Assert.Equal(0, TestCard.SweepX(0, 1000, 20));
        Assert.Equal(980, TestCard.SweepX(TestCard.SweepPeriodMs / 2, 1000, 20), 6);
        Assert.Equal(0, TestCard.SweepX(TestCard.SweepPeriodMs, 1000, 20), 6);
    }

    [Fact]
    public void ClockShowsFrames()
    {
        Assert.Equal("00:01:05:30", TestCard.Clock(65_500));
    }

    [Fact]
    public void SessionAddsOneTestCardAssetAndCueAcrossTheWall()
    {
        var session = new ProducerSession();
        session.NewShow();
        session.Show!.Displays = [Disp("a", 0, 1), Disp("b", 1920, 2)];
        session.AddTestCard();
        session.AddTestCard();
        var show = session.Show!;
        var asset = Assert.Single(show.Assets, TestCard.IsTestCard);
        Assert.Equal(3840, asset.Width);
        var cues = show.Timelines.SelectMany(t => t.Cues).Where(c => c.AssetId == asset.Id).ToList();
        Assert.NotEmpty(cues);
        Assert.All(cues, c => Assert.Equal(100, c.Scale.X));
    }
}
