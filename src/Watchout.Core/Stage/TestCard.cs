using Watchout.Core.Models;

namespace Watchout.Core.Stage;

/// <summary>One physical output (LED processor, splicer port, TV) as it appears inside the test card.</summary>
public readonly record struct TestCardTile(
    string DisplayId,
    string Name,
    int Channel,
    double X,
    double Y,
    double W,
    double H,
    double PixelW,
    double PixelH,
    int Index);

/// <summary>
/// Splicer / processor test card: grid, per-display tiles with name + channel + resolution,
/// colour bars, grey ramp, centre circle and a sweeping sync bar. Drawn live so a bar that
/// crosses the seam between two controllers shows any frame offset between them.
/// </summary>
public static class TestCard
{
    public const string Url = "procedural:testcard";
    public const string AssetName = "Splicer Test Card";
    public const double DurationMs = 60_000;
    public const double SweepPeriodMs = 4000;
    public const double DefaultWidth = 3840;
    public const double DefaultHeight = 1080;

    public static bool IsTestCard(Asset? asset) =>
        asset is not null && string.Equals(asset.Url, Url, StringComparison.OrdinalIgnoreCase);

    public static bool IsTestCardUrl(string? url) =>
        string.Equals(url, Url, StringComparison.OrdinalIgnoreCase);

    public static ImportedMedia Media(IEnumerable<Display> displays, string? existingId = null)
    {
        var wall = StageGeometry.WallRect(displays);
        var w = wall is { W: > 0 } ? Math.Round(wall.Value.W) : DefaultWidth;
        var h = wall is { H: > 0 } ? Math.Round(wall.Value.H) : DefaultHeight;
        return new ImportedMedia
        {
            Id = existingId ?? Ids.New("ast"),
            Name = AssetName,
            Kind = AssetKind.Procedural,
            Width = w,
            Height = h,
            Duration = DurationMs,
            Fps = 60,
            Url = Url,
            Codec = "Procedural",
            Color = "#f5a623",
            Notes = $"Test card {w:0}×{h:0} — one tile per display, grid, bars, ramp and a sync sweep",
        };
    }

    /// <summary>
    /// Displays that overlap the card, in card pixels. <paramref name="cue"/> is where the card sits on the Stage;
    /// <paramref name="layerW"/>/<paramref name="layerH"/> is the card's own pixel size.
    /// </summary>
    public static IReadOnlyList<TestCardTile> Tiles(
        IEnumerable<Display> displays, StageRect cue, double layerW, double layerH)
    {
        if (cue.W <= 0 || cue.H <= 0 || layerW <= 0 || layerH <= 0) return [];
        var kx = layerW / cue.W;
        var ky = layerH / cue.H;
        var tiles = new List<TestCardTile>();
        var index = 0;
        foreach (var d in displays.Where(d => d.Enabled))
        {
            var i = index++;
            if (d.X >= cue.X + cue.W || d.X + d.Width <= cue.X) continue;
            if (d.Y >= cue.Y + cue.H || d.Y + d.Height <= cue.Y) continue;
            tiles.Add(new TestCardTile(
                d.Id, d.Name, d.Channel <= 0 ? 1 : d.Channel,
                (d.X - cue.X) * kx, (d.Y - cue.Y) * ky,
                d.Width * kx, d.Height * ky,
                d.Width, d.Height, i));
        }
        return tiles;
    }

    /// <summary>Left edge of the sync bar, 0 → <paramref name="width"/> - <paramref name="barWidth"/>, then back.</summary>
    public static double SweepX(double localTimeMs, double width, double barWidth)
    {
        var travel = Math.Max(0, width - barWidth);
        if (travel <= 0) return 0;
        var phase = localTimeMs / SweepPeriodMs;
        phase -= Math.Floor(phase);
        var tri = phase < 0.5 ? phase * 2 : (1 - phase) * 2;
        return tri * travel;
    }

    public static string Clock(double localTimeMs, double fps = 60)
    {
        var ms = Math.Max(0, localTimeMs);
        var total = (long)(ms / 1000);
        var frame = (long)Math.Floor(ms / 1000 * fps) % (long)fps;
        return $"{total / 3600:00}:{total / 60 % 60:00}:{total % 60:00}:{frame:00}";
    }
}
