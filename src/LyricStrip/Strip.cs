using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

static class Strip
{
    public const int W = 704, H = 112, Part = W / 4;
    static readonly Color Amber = Color.FromArgb(238, 216, 48);
    static readonly Color Linen = Color.FromArgb(75, 151, 221);

    static Bitmap Blank()
    {
        var result = new Bitmap(W, H);
        using var g = Graphics.FromImage(result);
        g.Clear(Color.Black);
        return result;
    }

    public static Bitmap Compose(Bitmap source, ScrollState motion)
    {
        if (source == null) { motion.Reset(); return null; }
        return LineLayout.Analyze(source, source.Height / 4, motion).Draw(source);
    }

    public static Bitmap Message(string text, bool sample = false)
    {
        var b = Blank();
        using var g = Graphics.FromImage(b);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Microsoft YaHei UI", sample ? 49 : 36, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var light = new SolidBrush(sample ? Linen : Color.WhiteSmoke);
        using var warm = new SolidBrush(Amber);
        g.DrawString(text, font, light, new PointF(W / 2, H / 2 - 1), fmt);
        if (sample)
        {
            g.SetClip(new Rectangle(0, 0, 321, H));
            g.DrawString(text, font, warm, new PointF(W / 2, H / 2 - 1), fmt);
        }
        return b;
    }
    public static byte[] Slice(Bitmap b, int i)
    {
        using var part = b.Clone(new Rectangle(i * Part, 0, Part, H), PixelFormat.Format32bppRgb);
        using var mem = new MemoryStream();
        part.Save(mem, ImageFormat.Png);
        return mem.ToArray();
    }

    public static void Assets()
    {
        using var raw = Message("晚风吹过城市的屋顶", true);
        using var demo = LineLayout.Analyze(raw, 0).Draw(raw);
        foreach (var title in new[] { "听", "春日", "今晚一起去看星星", "轻轻推开窗让风穿过这座小城", "Walking home tonight" })
        {
            using var sample = Message(title, true);
            using var frame = LineLayout.Analyze(sample, 0).Draw(sample);
            for (int i = 1; i < 4; i++) for (int dx = -5; dx < 5; dx++) for (int y = 0; y < H; y++)
                        if (frame.GetPixel(i * Part + dx, y).GetBrightness() > 0) throw new Exception("Non-empty seam");
        }
        demo.Save("../demo.png", ImageFormat.Png);
        using var combined = Blank();
        using (var draw = Graphics.FromImage(combined))
        {
            for (int i = 0; i < 4; i++)
            {
                using var stream = new MemoryStream(Slice(demo, i));
                using var part = new Bitmap(stream);
                draw.DrawImageUnscaled(part, Part * i, 0);
            }
        }
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (combined.GetPixel(x, y) != demo.GetPixel(x, y)) throw new Exception("Segment mismatch");
        Console.WriteLine("Four 176x112 PNG segments reconstruct 704x112 pixel-for-pixel.");
        for (int i = 0; i <= 4; i++)
        {
            using var icon = new Bitmap(144, 144);
            using var g = Graphics.FromImage(icon);
            g.Clear(Color.Black);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(Amber);
            for (int j = 0; j < 4; j++)
            {
                brush.Color = i == 0 || i == j + 1 ? Amber : Color.FromArgb(80, 75, 70);
                int h = new[] { 28, 52, 40, 21 }[j];
                g.FillRectangle(brush, 21 + j * 27, 44 - h / 2, 18, h);
            }
            using var font = new Font("Segoe UI", 33, FontStyle.Bold, GraphicsUnit.Pixel);
            using var fmt = new StringFormat() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(i == 0 ? "LRC" : $"0{i}", font, Brushes.White, 72, 102, fmt);
            icon.Save(i == 0 ? "icon.png" : $"part{i}.png", ImageFormat.Png);
        }
    }
}
