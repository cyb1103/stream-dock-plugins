using System.Drawing.Imaging;
using System.Diagnostics;

// A warm solid glyph moves between blue ones. Its neighbors enter and leave
// the viewport, changing the measured ink width and height of the line.
static Bitmap Sample(int width, int pitch, int x)
{
    int height = 2 * pitch + 20;
    var b = new Bitmap(width, height, PixelFormat.Format32bppRgb);
    using var g = Graphics.FromImage(b);
    for (int p = x % pitch - pitch; p < width; p += pitch)
    {
        if (p != x && (p - x) / pitch % 7 == 2) continue;
        int h = pitch - (p == x ? 10 : (p < pitch || p > width - pitch ? 3 : 7));
        g.FillRectangle(p == x ? Brushes.Gold : Brushes.DodgerBlue, p, height * 5 / 8 - h / 2, pitch - 6, h);
    }
    return b;
}

static unsafe Rectangle Marker(Bitmap b)
{
    int left = b.Width, top = b.Height, right = -1, bottom = -1;
    var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
    try
    {
        for (int y = 0; y < b.Height; y++)
        {
            byte* row = (byte*)data.Scan0 + y * data.Stride;
            for (int x = 0; x < b.Width; x++)
            {
                byte* pixel = row + 4 * x;
                if ((x % Strip.Part < 8 || x % Strip.Part >= Strip.Part - 8) && (pixel[0] | pixel[1] | pixel[2]) != 0)
                    throw new Exception("Non-black panel margin");
                if (pixel[2] < 160 || pixel[0] > 100) continue;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        }
    }
    finally { b.UnlockBits(data); }
    if (right < left) throw new Exception("Marker missing");
    return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
}

var motion = new ScrollState();
foreach (var (width, pitch) in new[] { (704, 49), (953, 51), (1280, 62), (480, 38) })
{
    var stable = new List<Rectangle>();
    var adaptive = new List<Rectangle>();
    var watch = new Stopwatch();
    for (int x = 0; x <= width - pitch; x += 3)
    {
        using var row = Sample(width, pitch, x);
        watch.Start();
        using var frame = Strip.Compose(row, motion);
        watch.Stop();
        using var oldFrame = LineLayout.Analyze(row, row.Height / 4).Draw(row);
        stable.Add(Marker(frame));
        adaptive.Add(Marker(oldFrame));
    }
    int minH = stable.Min(r => r.Height), maxH = stable.Max(r => r.Height);
    int minW = stable.Min(r => r.Width), maxW = stable.Max(r => r.Width);
    Console.WriteLine($"{width}px, {stable.Count} frames, adaptive height {adaptive.Min(r => r.Height)}..{adaptive.Max(r => r.Height)}, locked height {minH}..{maxH}, width {minW}..{maxW}, {watch.Elapsed.TotalMilliseconds/stable.Count:F3} ms/frame");
    if (maxH != minH || stable.Select(r => r.Y).Distinct().Count() != 1 || maxW - minW > 2 ||
        stable.Select(r => r.Left / Strip.Part).Distinct().Count() != 4)
        throw new Exception("Unstable or split marker");
}

// Mark both radicals of one Chinese character. Even if its interior has a
// clear column, both sides should cross each physical seam together.
foreach (var (width, fontSize) in new[] { (704, 48), (921, 54) })
{
    using var source = new Bitmap(width * 3, 120, PixelFormat.Format32bppRgb);
    using var font = new Font("Microsoft YaHei UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
    using var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap };
    int start = (width / fontSize + 1) * fontSize;
    string content = "树影轻摇街灯旁的小桥有几只风筝缓缓升到云朵上面";
    using (var g = Graphics.FromImage(source))
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawString(content, font, Brushes.DodgerBlue, start - content.Length * fontSize, 35, fmt);
        g.DrawString("明", font, Brushes.Gold, start, 35, fmt);
        g.DrawString(content, font, Brushes.DodgerBlue, start + fontSize, 35, fmt);
    }
    int split = 0, count = 0;
    var markers = new List<Rectangle>();
    for (int x = width - fontSize * 2; x >= fontSize; x -= 3)
    {
        using var row = source.Clone(new Rectangle(start - x, 0, width, source.Height), PixelFormat.Format32bppRgb);
        using var frame = Strip.Compose(row, motion);
        var box = Marker(frame);
        if (box.Left / Strip.Part != (box.Right - 1) / Strip.Part) split++;
        markers.Add(box);
        count++;
    }
    Console.WriteLine($"CJK {width}px, {count} frames, split {split}, height {markers.Min(r=>r.Height)}..{markers.Max(r=>r.Height)}");
    if (split != 0 || markers.Select(m => m.Height).Distinct().Count() != 1) throw new Exception("Unstable Chinese character");
}

using (var full = Sample(704, 46, 300))
using (var frame = Strip.Compose(full, motion))
{
    if (motion.Em == 0) throw new Exception("Scroll did not start");
    using var gap = new Bitmap(full.Width, full.Height);
    using var empty = Strip.Compose(gap, motion);
    if (empty != null || motion.Em == 0) throw new Exception("Brief blank reset");
    using (var draw = Graphics.FromImage(gap)) draw.FillRectangle(Brushes.Gold, 1, 44, 210, 40);
    using var tail = Strip.Compose(gap, motion);
    if (motion.Em == 0) throw new Exception("Clipped tail enlarged");
    using var shortLine = Strip.Message("微风", true);
    if (shortLine.Size != full.Size) throw new Exception("Test requires matching viewport sizes");
    using var compact = Strip.Compose(shortLine, motion);
    using var expected = LineLayout.Analyze(shortLine, shortLine.Height / 4).Draw(shortLine);
    if (motion.Em != 0 || Enumerable.Range(0, 4).Any(i => !Strip.Slice(compact, i).SequenceEqual(Strip.Slice(expected, i))))
        throw new Exception("Short line layout changed");
    using var next = Strip.Compose(full, motion);
    if (Strip.Compose(null, motion) != null || motion.Em != 0) throw new Exception("Missing window did not reset");
}
Console.WriteLine("PASS: viewport changes, brief blank, short line, missing window");

// The middle glyph is equidistant from two gaps. Brightening the antialiased
// edge of its neighbor must not move it from one panel to another.
static Bitmap Highlight(bool bright, int shift = 0, int count = 15)
{
    var row = new Bitmap(662, 146, PixelFormat.Format32bppRgb);
    using var draw = Graphics.FromImage(row);
    for (int i = 0; i < count; i++)
    {
        int x = (row.Width - count * 36) / 2 + i * 36 + 2 + shift;
        var brush = i == count / 2 ? Brushes.Gold : bright ? Brushes.LimeGreen : Brushes.DodgerBlue;
        draw.FillRectangle(brush, x, 62, 32, 36);
        if (bright && i == count / 2 + 1) draw.FillRectangle(brush, x - 2, 69, 2, 24);
    }
    return row;
}

foreach (int count in new[] { 15, 9 })
{
    motion.Reset();
    using var plain = Highlight(false, count: count);
    using var lit = Highlight(true, count: count);
    using var a = Strip.Compose(plain, motion);
    using var b = Strip.Compose(lit, motion);
    using var unpinned = Strip.Compose(lit, new ScrollState());
    if (count == 15 && Marker(a).Left / Strip.Part == Marker(unpinned).Left / Strip.Part)
        throw new Exception("Fixture failed to reproduce a panel jump");
    if (Marker(a) != Marker(b)) throw new Exception("Highlight moved the same character");
    if (Enumerable.Range(0, 4).All(i => Strip.Slice(a, i).SequenceEqual(Strip.Slice(b, i))))
        throw new Exception("Highlight colors stopped updating");
    for (int i = 0; i < 50; i++)
    {
        using var frame = Strip.Compose(i % 2 == 0 ? plain : lit, motion);
        if (Marker(frame) != Marker(a)) throw new Exception("Unstable panel assignment");
    }
    var initial = motion.Anchor;
    using var moved = Highlight(false, 1, count);
    using var next = Strip.Compose(moved, motion);
    if (ReferenceEquals(initial, motion.Anchor)) throw new Exception("Real movement mistaken for color");
    motion.Reset();
    if (motion.Anchor != null) throw new Exception("Layout not released");
}
Console.WriteLine("PASS: fixed panel assignment, live recoloring and 1px scroll");
