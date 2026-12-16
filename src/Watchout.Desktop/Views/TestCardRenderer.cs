using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Watchout.Core.Stage;

namespace Watchout.Desktop.Views;

/// <summary>
/// Splicer test card in the d3 / Resolume spirit: pixel grid with coordinates, one labelled tile per
/// display, colour bars, grey ramp, circle + diagonals for geometry, and a sweep bar plus clock
/// that expose frame offset between outputs.
/// </summary>
static class TestCardRenderer
{
    static readonly Color[] TilePalette =
    [
        Color.FromRgb(0x38, 0xbd, 0xf8),
        Color.FromRgb(0xf5, 0xa6, 0x23),
        Color.FromRgb(0x4a, 0xde, 0x80),
        Color.FromRgb(0xfb, 0x71, 0x85),
        Color.FromRgb(0xa7, 0x8b, 0xfa),
        Color.FromRgb(0xfa, 0xcc, 0x15),
    ];

    static readonly Color[] Bars =
    [
        Color.FromRgb(0xff, 0xff, 0xff), Color.FromRgb(0xff, 0xff, 0x00), Color.FromRgb(0x00, 0xff, 0xff),
        Color.FromRgb(0x00, 0xff, 0x00), Color.FromRgb(0xff, 0x00, 0xff), Color.FromRgb(0xff, 0x00, 0x00),
        Color.FromRgb(0x00, 0x00, 0xff), Color.FromRgb(0x00, 0x00, 0x00),
    ];

    static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)));
    static readonly Brush White = Freeze(new SolidColorBrush(Colors.White));
    static readonly Brush Black = Freeze(new SolidColorBrush(Colors.Black));
    static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromRgb(0xa1, 0xa1, 0xaa)));
    static readonly Typeface Face = new("Segoe UI");
    static readonly Typeface Mono = new("Consolas");

    static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }

    static Pen MakePen(Color c, double thickness)
    {
        var p = new Pen(new SolidColorBrush(c), thickness);
        p.Freeze();
        return p;
    }

    static FormattedText Text(string s, double size, Brush brush, Typeface? face = null) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face ?? Face, Math.Max(6, size), brush, 1.25);

    static void Label(DrawingContext dc, string s, double size, Brush brush, double cx, double top, Typeface? face = null)
    {
        var ft = Text(s, size, brush, face);
        dc.DrawText(ft, new Point(cx - ft.Width / 2, top));
    }

    public static void Render(
        DrawingContext dc, double w, double h, double localTimeMs, IReadOnlyList<TestCardTile> tiles)
    {
        dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));
        var unit = Math.Max(8, Math.Min(w, h) / 1080.0 * 100);
        DrawGrid(dc, w, h, unit);
        foreach (var tile in tiles) DrawTile(dc, tile);
        if (tiles.Count == 0) DrawTile(dc, new TestCardTile("", "Test card", 1, 0, 0, w, h, w, h, 0));
        DrawSweep(dc, w, h, localTimeMs);
        DrawFrame(dc, w, h);
    }

    static void DrawGrid(DrawingContext dc, double w, double h, double step)
    {
        var minor = MakePen(Color.FromArgb(0x40, 0xff, 0xff, 0xff), 1);
        var major = MakePen(Color.FromArgb(0x90, 0xff, 0xff, 0xff), 1.5);
        var every = 5;
        var n = 0;
        for (var x = 0.0; x <= w + 0.5; x += step, n++)
            dc.DrawLine(n % every == 0 ? major : minor, new Point(x, 0), new Point(x, h));
        n = 0;
        for (var y = 0.0; y <= h + 0.5; y += step, n++)
            dc.DrawLine(n % every == 0 ? major : minor, new Point(0, y), new Point(w, y));

        var size = Math.Max(10, step * 0.16);
        n = 0;
        for (var x = 0.0; x < w; x += step, n++)
        {
            if (n % every != 0) continue;
            dc.DrawText(Text($"{x:0}", size, Dim, Mono), new Point(x + 3, 2));
        }
        n = 0;
        for (var y = 0.0; y < h; y += step, n++)
        {
            if (n % every != 0 || y <= 0) continue;
            dc.DrawText(Text($"{y:0}", size, Dim, Mono), new Point(3, y + 2));
        }
    }

    static void DrawTile(DrawingContext dc, TestCardTile tile)
    {
        var accent = TilePalette[tile.Index % TilePalette.Length];
        var pen = MakePen(accent, Math.Max(3, Math.Min(tile.W, tile.H) / 180));
        var rect = new Rect(tile.X, tile.Y, tile.W, tile.H);
        dc.PushClip(new RectangleGeometry(rect));

        var tint = Color.FromArgb(0x26, accent.R, accent.G, accent.B);
        dc.DrawRectangle(new SolidColorBrush(tint), null, rect);

        var cx = tile.X + tile.W / 2;
        var cy = tile.Y + tile.H / 2;
        var min = Math.Min(tile.W, tile.H);

        var barH = tile.H * 0.12;
        var barW = tile.W / Bars.Length;
        for (var i = 0; i < Bars.Length; i++)
            dc.DrawRectangle(new SolidColorBrush(Bars[i]), null, new Rect(tile.X + i * barW, tile.Y, barW + 1, barH));

        var rampY = tile.Y + tile.H - barH;
        const int steps = 11;
        var stepW = tile.W / steps;
        for (var i = 0; i < steps; i++)
        {
            var g = (byte)Math.Round(i / (double)(steps - 1) * 255);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(g, g, g)), null, new Rect(tile.X + i * stepW, rampY, stepW + 1, barH));
            var tx = (i * 10).ToString(CultureInfo.InvariantCulture);
            var fg = i < 6 ? White : Black;
            Label(dc, tx, barH * 0.28, fg, tile.X + i * stepW + stepW / 2, rampY + barH * 0.36, Mono);
        }

        var diag = MakePen(Color.FromArgb(0x90, 0xff, 0xff, 0xff), 1.5);
        dc.DrawLine(diag, new Point(tile.X, tile.Y), new Point(tile.X + tile.W, tile.Y + tile.H));
        dc.DrawLine(diag, new Point(tile.X + tile.W, tile.Y), new Point(tile.X, tile.Y + tile.H));

        var circle = MakePen(accent, Math.Max(2, min / 220));
        dc.DrawEllipse(null, circle, new Point(cx, cy), min * 0.34, min * 0.34);
        dc.DrawEllipse(null, circle, new Point(cx, cy), min * 0.17, min * 0.17);
        var cross = MakePen(Colors.White, 1.5);
        dc.DrawLine(cross, new Point(cx, tile.Y + barH), new Point(cx, rampY));
        dc.DrawLine(cross, new Point(tile.X, cy), new Point(tile.X + tile.W, cy));

        DrawCornerMarks(dc, tile, accent, min);
        DrawChecker(dc, tile, min);

        var plate = new Rect(cx - min * 0.3, cy - min * 0.115, min * 0.6, min * 0.23);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xd8, 0, 0, 0)), null, plate, min * 0.02, min * 0.02);
        Label(dc, tile.Name, min * 0.07, White, cx, plate.Y + plate.Height * 0.08);
        Label(dc, $"OUTPUT {tile.Channel}", min * 0.04, new SolidColorBrush(accent), cx, plate.Y + plate.Height * 0.52);
        Label(dc, $"{tile.PixelW:0} × {tile.PixelH:0}", min * 0.04, White, cx, plate.Y + plate.Height * 0.73);

        dc.Pop();
        dc.DrawRectangle(null, pen, new Rect(tile.X + pen.Thickness / 2, tile.Y + pen.Thickness / 2,
            Math.Max(1, tile.W - pen.Thickness), Math.Max(1, tile.H - pen.Thickness)));

        var coord = $"X {tile.X:0}  Y {tile.Y:0}";
        var small = Math.Max(10, min * 0.03);
        var ft = Text(coord, small, White, Mono);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xb0, 0, 0, 0)), null,
            new Rect(tile.X + 6, tile.Y + barH + 6, ft.Width + 10, ft.Height + 4));
        dc.DrawText(ft, new Point(tile.X + 11, tile.Y + barH + 8));
    }

    static void DrawCornerMarks(DrawingContext dc, TestCardTile tile, Color accent, double min)
    {
        var len = min * 0.08;
        var brush = new SolidColorBrush(accent);
        var l = tile.X;
        var t = tile.Y + tile.H * 0.12;
        var r = tile.X + tile.W;
        var b = tile.Y + tile.H * 0.88;
        void Tri(Point a, Point p1, Point p2)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(a, true, true);
                c.LineTo(p1, true, false);
                c.LineTo(p2, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }
        Tri(new Point(l, t), new Point(l + len, t), new Point(l, t + len));
        Tri(new Point(r, t), new Point(r - len, t), new Point(r, t + len));
        Tri(new Point(l, b), new Point(l + len, b), new Point(l, b - len));
        Tri(new Point(r, b), new Point(r - len, b), new Point(r, b - len));
    }

    /// <summary>1 px checkerboard shows if a processor is scaling or filtering the picture.</summary>
    static void DrawChecker(DrawingContext dc, TestCardTile tile, double min)
    {
        const int cell = 1;
        const int cells = 24;
        var x0 = tile.X + tile.W * 0.04;
        var y0 = tile.Y + tile.H * 0.5 - cells * cell / 2.0;
        dc.DrawRectangle(Black, null, new Rect(x0, y0, cells * cell, cells * cell));
        for (var y = 0; y < cells; y++)
            for (var x = 0; x < cells; x++)
                if ((x + y) % 2 == 0)
                    dc.DrawRectangle(White, null, new Rect(x0 + x * cell, y0 + y * cell, cell, cell));
        dc.DrawText(Text("1px", Math.Max(9, min * 0.02), Dim, Mono), new Point(x0 + cells * cell + 4, y0 + 4));
    }

    static void DrawSweep(DrawingContext dc, double w, double h, double localTimeMs)
    {
        var barW = Math.Max(8, w / 160);
        var x = TestCard.SweepX(localTimeMs, w, barW);
        dc.DrawRectangle(White, null, new Rect(x, 0, barW, h));
        var halo = new SolidColorBrush(Color.FromArgb(0x50, 0xff, 0xff, 0xff));
        dc.DrawRectangle(halo, null, new Rect(x - barW, 0, barW * 3, h));

        var flashOn = (long)(localTimeMs / 500) % 2 == 0;
        var box = Math.Max(24, Math.Min(w, h) / 12);
        dc.DrawRectangle(flashOn ? White : Black, null, new Rect(w / 2 - box / 2, h / 2 + box, box, box));

        var clock = TestCard.Clock(localTimeMs);
        var size = Math.Max(14, Math.Min(w, h) / 22);
        var ft = Text(clock, size, White, Mono);
        var pad = size * 0.3;
        var cx = w / 2;
        var top = h / 2 - ft.Height - box * 0.4;
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xe0, 0, 0, 0)), null,
            new Rect(cx - ft.Width / 2 - pad, top - pad / 2, ft.Width + pad * 2, ft.Height + pad));
        dc.DrawText(ft, new Point(cx - ft.Width / 2, top));
    }

    static void DrawFrame(DrawingContext dc, double w, double h)
    {
        var edge = MakePen(Colors.White, 2);
        dc.DrawRectangle(null, edge, new Rect(1, 1, Math.Max(1, w - 2), Math.Max(1, h - 2)));
    }
}
