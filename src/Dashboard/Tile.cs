using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

// The host stores these identifiers permanently. down/up now carry temperatures,
// focus carries both directions of traffic. All geometry is in 144-unit key space.
sealed class Tile
{
    public static readonly string[] Keys = { "cpu", "gpu", "ram", "vram", "clock", "down", "up", "focus", "mouse", "keyboard" };
    static readonly Color Paper = Hex("F6F2E9"), Black = Hex("0D0E0E"),
        Ryzen = Hex("EC9164"), Nvidia = Hex("A8BE78"), Sand = Hex("D9BD91"),
        Sage = Hex("ADB8A0"), Bone = Hex("D4CEC1"), Low = Hex("FF8469");
    static readonly FontFamily Face = new("Bahnschrift");
    readonly Graphics g;
    static Color Hex(string code) => ColorTranslator.FromHtml("#" + code);

    Tile(Graphics canvas)
    {
        g = canvas;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Black);
    }

    public static Bitmap Draw(string key, double n, string mode = "AUTO", double upload = -1,
                              bool game = false, DateTime? time = null, bool placeholder = false, int size = 144, bool charging = false)
    {
        var image = new Bitmap(size, size);
        using var canvas = Graphics.FromImage(image);
        canvas.ScaleTransform(size / 144f, size / 144f);
        var tile = new Tile(canvas);
        switch (key)
        {
            case "cpu": tile.Chip(n); break;
            case "gpu": tile.Turbine(n); break;
            case "ram": tile.Dimm(n); break;
            case "vram": tile.Stack(n); break;
            case "clock": tile.FlipClock(time ?? DateTime.Now, game, mode != "AUTO", placeholder); break;
            case "down": tile.Thermometer(n); break;
            case "up": tile.Dial(n); break;
            case "focus": tile.Traffic(n, upload); break;
            case "mouse": tile.Mouse(n, charging); break;
            case "keyboard": tile.Keyboard(n); break;
            default: throw new ArgumentOutOfRangeException(nameof(key));
        }
        return image;
    }

    // Lettering surrounds a clear middle band for the native monitor title.
    public static Bitmap SystemMonitorBackground()
    {
        var b = new Bitmap(144, 144);
        using var canvas = Graphics.FromImage(b);
        var t = new Tile(canvas);
        t.Type("CPU", Ryzen, 72, 23, 21, 62, 1.1f);
        t.Line(Ryzen, 5, new(14, 49), new(14, 34), new(24, 24), new(32, 24));
        t.Line(Ryzen, 5, new(130, 49), new(130, 34), new(120, 24), new(112, 24));
        t.Line(Ryzen, 5, new(14, 98), new(14, 107), new(24, 117), new(120, 117), new(130, 107), new(130, 98));
        // A host-rendered title can change, but its background PNG cannot.
        // Use symmetric pins instead of a decorative half-full thermometer.
        for (int x = 42; x <= 102; x += 20) t.Line(Ryzen, 5, new(x, 118), new(x, 128));
        return b;
    }

    public static string Url(Bitmap b)
    {
        using var s = new MemoryStream();
        b.Save(s, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(s.ToArray());
    }

    static Pen Ink(Color c, float width) => new(c, width)
    {
        StartCap = LineCap.Round,
        EndCap = LineCap.Round,
        LineJoin = LineJoin.Round
    };
    void Line(Color c, float width, params PointF[] p)
    {
        using var pen = Ink(c, width);
        g.DrawLines(pen, p);
    }
    void Fill(Color c, GraphicsPath path)
    {
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }
    void Stroke(Color c, float width, GraphicsPath path)
    {
        using var pen = Ink(c, width);
        g.DrawPath(pen, path);
    }
    void Dot(Color c, float x, float y, float r)
    {
        using var b = new SolidBrush(c);
        g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
    }
    void Box(Color c, float x, float y, float w, float h, float r, float stroke = 0)
    {
        using var path = new GraphicsPath();
        float d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        if (stroke > 0) Stroke(c, stroke, path);
        else Fill(c, path);
    }

    // Fit actual letter outlines, not the font's line box. Width changes never
    // move the baseline, including when a reading jumps from 99 to 100.
    void Type(string text, Color c, float x, float y, float height, float width, float aspect = 1, FontFamily face = null)
    {
        using var path = new GraphicsPath();
        path.FillMode = FillMode.Winding;
        path.AddString(text, face ?? Face, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
        var bounds = path.GetBounds();
        float sy = height / bounds.Height, sx = Math.Min(width / bounds.Width, sy * aspect);
        using var matrix = new Matrix(sx, 0, 0, sy, x - sx * (bounds.Left + bounds.Width / 2), y - sy * (bounds.Top + bounds.Height / 2));
        path.Transform(matrix);
        Fill(c, path);
    }

    void Value(double n, float x, float y, float h, float w, string suffix = "%", bool battery = false)
    {
        if (n < 0) { Type("—", Bone, x, y, 5, 31, 2); return; }
        string s = n.ToString("0", CultureInfo.InvariantCulture);
        float unitHeight = h * .62f, gap = 4;
        float unitWidth = Math.Min(w * .31f, unitHeight * (suffix == "%" ? 1.02f : 1.35f));
        float digitsWidth = Math.Min(w - unitWidth - gap, h * (s.Length * .78f));
        float left = x - (digitsWidth + unitWidth + gap) / 2;
        var color = battery && n <= 20 ? Low : Paper;
        Type(s, color, left + digitsWidth / 2, y, h, digitsWidth, 1.25f);
        Type(suffix, color, left + digitsWidth + gap + unitWidth / 2, y + (h - unitHeight) * .47f, unitHeight, unitWidth, 1.12f);
    }

    static float Fraction(double n) => double.IsFinite(n) ? (float)Math.Clamp(n / 100, 0, 1) : 0;

    // Clip a rounded track instead of giving small readings an artificial minimum.
    void Meter(double n, Color ink, Color track, float x, float y, float width, float height)
    {
        Box(track, x, y, width, height, height / 2);
        if (Fraction(n) == 0) return;
        var state = g.Save();
        g.SetClip(new RectangleF(x, y - 1, Fraction(n) * width, height + 2), CombineMode.Intersect);
        Box(ink, x, y, width, height, height / 2);
        g.Restore(state);
    }

    void Chip(double n)
    {
        // Pin grid and CPU wordmark share the top edge of the package.
        for (int i = 0; i < 4; i++)
        {
            int pos = 42 + 20 * i;
            Line(Ryzen, 6, new(9, pos), new(22, pos));
            Line(Ryzen, 6, new(122, pos), new(135, pos));
            Line(Ryzen, 6, new(pos, 120), new(pos, 133));
            Line(Ryzen, 6, new(pos, 10), new(pos, 23));
        }
        Box(Hex("231915"), 21, 23, 102, 97, 13);
        Box(Ryzen, 21, 23, 102, 97, 13, 5);
        Box(Ryzen, 37, 20, 70, 29, 5);
        Type("CPU", Black, 72, 34, 20, 55, 1.1f);
        Value(n, 72, 76, 38, 85);
        Meter(n, Ryzen, Hex("593B2B"), 33, 103, 78, 9);
    }

    void Turbine(double n)
    {
        // A swept fan surrounds the hub, with space for the GPU lettering below.
        using var blade = new GraphicsPath();
        blade.AddBezier(66, 6, 74, 5, 81, 7, 89, 9);
        blade.AddBezier(89, 9, 82, 11, 79, 16, 77, 22);
        blade.AddLine(77, 22, 61, 23);
        blade.AddBezier(61, 23, 64, 18, 68, 11, 66, 6);
        blade.CloseFigure();
        // Each blade represents 1/11 of GPU load, with a partial leading blade.
        // This is independent of fan RPM, and never runs on an animation timer.
        const int count = 11;
        float units = Fraction(n) * count;
        var off = Hex("343D2F");
        for (int i = 0; i < count; i++)
        {
            var state = g.Save();
            g.TranslateTransform(72, 70);
            g.RotateTransform((i - 5) * 24.5f);
            g.TranslateTransform(-72, -70);
            float fill = Math.Clamp(units - i, 0, 1);
            if (fill < 1) Fill(off, blade);
            if (fill > 0)
            {
                if (fill < 1) g.SetClip(new RectangleF(60, 0, 30 * fill, 28), CombineMode.Intersect);
                Fill(Nvidia, blade);
            }
            g.Restore(state);
        }
        Value(n, 72, 69, 37, 77);
        Type("GPU", Nvidia, 72, 121, 22, 59, 1.14f);
    }

    void Dimm(double n)
    {
        // The edge connector is a ten-segment usage meter.
        for (int i = 0; i < 10; i++)
            Meter(10 * n - 100 * i, Sand, Hex("4A4034"), 13 + 12 * i, 114, 9, 9);
        Box(Sand, 10, 24, 124, 87, 9);
        Box(Hex("211F1A"), 15, 55, 114, 51, 5);
        foreach (int x in new[] { 9, 135 }) Dot(Black, x, 77, 10);
        Type("RAM", Black, 72, 40, 20, 68, 1.14f);
        Value(n, 72, 80, 37, 90);
    }

    void Stack(double n)
    {
        // Slanted dies with their edges repeated down the right hand side.
        Line(Hex("697460"), 5, new(24, 110), new(118, 110), new(134, 49));
        Meter(n, Sage, Hex("323A30"), 22, 119, 102, 10);
        using var die = new GraphicsPath();
        die.AddPolygon(new PointF[] { new(28, 19), new(130, 19), new(110, 97), new(8, 97) });
        Fill(Hex("191F19"), die);
        Stroke(Sage, 5, die);
        Box(Black, 39, 12, 78, 21, 2);
        Type("VRAM", Sage, 79, 24, 20, 71, 1.1f);
        Value(n, 70, 65, 36, 79);
    }

    void FlipClock(DateTime time, bool game, bool manual, bool placeholder)
    {
        var ink = game ? Nvidia : Bone;
        string day = placeholder ? "DATE" : time.ToString("MM / dd", CultureInfo.InvariantCulture);
        Type(day, ink, 72, 27, 19, 83);
        if (game || manual)
        {
            if (game)
            {
                Box(ink, 9, 20, 17, 14, 5);
                Line(Black, 2, new(12, 27), new(18, 27));
                Line(Black, 2, new(15, 24), new(15, 30));
                Dot(Black, 22, 27, 1.8f);
            }
            Dot(manual ? Ryzen : ink, 126, 27, 4);
        }
        for (int i = 0; i < 2; i++)
        {
            int x = 8 + 66 * i;
            Box(ink, x, 48, 62, 77, 8);
            var saved = g.Save();
            g.SetClip(new Rectangle(x, 48, 62, 38));
            Box(game ? Hex("95A76E") : Hex("C4BDAF"), x, 48, 62, 77, 8);
            g.Restore(saved);
            string digits = placeholder ? "00" : time.ToString(i == 0 ? "HH" : "mm", CultureInfo.InvariantCulture);
            Type(digits, Black, x + 31, 86, 45, 48, 1.2f);
            Line(Black, 2, new(x, 86), new(x + 62, 86));
            Box(Black, x - 1, 81, 4, 10, 1);
            Box(Black, x + 59, 81, 4, 10, 1);
        }
    }

    void Thermometer(double n)
    {
        // The thermometer stem joins the baseline below the CPU legend.
        Line(Ryzen, 5, new(29, 57), new(115, 57), new(129, 67));
        Line(Ryzen, 5, new(29, 124), new(115, 124), new(129, 114));
        Box(Ryzen, 18, 16, 21, 95, 10);
        Dot(Ryzen, 28.5f, 107, 19.5f);
        Box(Black, 23, 21, 11, 93, 5);
        Dot(Black, 28.5f, 107, 14.5f);
        if (n >= 0)
        {
            Dot(Ryzen, 28.5f, 107, 9);
            Line(Ryzen, 5, new(28.5f, 105), new(28.5f, 99 - 72 * Math.Clamp((float)n / 100, 0, 1)));
        }
        Type("CPU", Ryzen, 81, 34, 21, 60, 1.13f);
        Value(n, 91, 91, 36, 77, "°C");
    }

    void Dial(double n)
    {
        // A 0–100 °C scale with a continuous fill and an exact white index.
        const float start = 166, sweep = 208;
        float ratio = Fraction(n);
        var track = Hex("353E30");
        using var pen = new Pen(track, 15);
        g.DrawArc(pen, 17, 22, 110, 110, start, sweep);
        if (ratio > 0)
        {
            pen.Color = Nvidia;
            g.DrawArc(pen, 17, 22, 110, 110, start, sweep * ratio);
        }
        for (int i = 1; i < 10; i++)
        {
            var tick = g.Save();
            g.TranslateTransform(72, 77);
            g.RotateTransform(-104 + 20.8f * i);
            Line(Black, 2.5f, new(0, -64), new(0, -48));
            g.Restore(tick);
        }
        if (n >= 0)
        {
            var pointer = g.Save();
            g.TranslateTransform(72, 77);
            g.RotateTransform(-104 + sweep * ratio);
            Line(Black, 9, new(0, -65), new(0, -43));
            Line(Paper, 5, new(0, -65), new(0, -43));
            g.Restore(pointer);
        }
        Type("GPU", Nvidia, 72, 62, 20, 54, 1.12f);
        Value(n, 72, 109, 36, 88, "°C");
    }

    void Traffic(double download, double upload)
    {
        void Row(double rate, bool down)
        {
            int y = down ? 42 : 102;
            Color c = down ? Hex("B0BFC8") : Sand;
            int dir = down ? 1 : -1;
            Line(c, 5, new(22, y - 19 * dir), new(22, y + 19 * dir));
            Line(c, 5, new(10, y + 7 * dir), new(22, y + 19 * dir), new(34, y + 7 * dir));
            Line(c, 4, new(22, y - 19 * dir), new(37, y - 19 * dir));
            if (rate < 0) { Type("—", Bone, 84, y, 5, 32, 2); return; }
            string unit = rate >= 1048064 ? "G" : rate >= 1023.5 ? "M" : "K";
            double v = rate >= 1048064 ? rate / 1048576 : rate >= 1023.5 ? rate / 1024 : rate;
            string s = v.ToString(v < 9.95 ? "0.0" : "0", CultureInfo.InvariantCulture);
            Type(s, Paper, 76, y, 32, 58, 1.1f);
            Type(unit, c, 122, y + 5, 21, 21, 1.16f);
        }
        Row(download, true);
        Row(upload, false);
    }

    void Mouse(double n, bool charging)
    {
        var shell = n >= 0 && n <= 20 ? Low : Bone;
        Box(shell, 21, 10, 102, 124, 43, 5);
        Line(shell, 4, new(72, 10), new(72, 59));
        Line(shell, 4, new(22, 59), new(122, 59));
        Box(Black, 60, 16, 24, 39, 10);
        if (charging)
        {
            using var bolt = new GraphicsPath();
            bolt.AddPolygon(new PointF[] { new(74, 18), new(59, 39), new(70, 39), new(67, 54), new(85, 31), new(74, 31), new(79, 18) });
            Fill(Nvidia, bolt);
        }
        else
        {
            Box(shell, 64, 19, 16, 33, 8);
            for (int j = 0; j < 3; j++) Line(Black, 2, new(68, 29 + j * 6), new(76, 29 + j * 6));
        }
        if (charging && n < 0)
        {
            using var chinese = new FontFamily("Microsoft YaHei");
            Type("充电中", Nvidia, 72, 91, 28, 83, face: chinese);
        }
        else
        {
            Value(n, 72, 89, 41, 83, "%", true);
            if (n >= 0) Meter(n, shell, Hex("45423E"), 45, 117, 54, 6);
        }
    }

    void Keyboard(double n)
    {
        // Compact key rows free up most of the enclosure for the charge reading.
        var shell = n >= 0 && n <= 20 ? Low : Bone;
        Box(shell, 8, 15, 128, 114, 13, 5);
        for (int row = 0; row < 2; row++)
        {
            int count = 8 - row;
            for (int j = 0; j < count; j++)
                Box(shell, 18 + row * 7 + 14 * j, 25 + row * 13, 10, 9, 2);
        }
        Value(n, 72, 82, 48, 108, "%", true);
        Meter(n, shell, Hex("45423E"), 37, 115, 70, 6);
    }
}
