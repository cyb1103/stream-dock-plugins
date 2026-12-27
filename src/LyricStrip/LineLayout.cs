using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

// Find column gaps in the player's rendered glyphs. No OCR or text is stored.
sealed class LineLayout
{
    const int Part = Strip.Part, Pad = 8;
    readonly int[] ink;
    readonly List<int> gaps = new();
    int top, bottom, left, right;
    readonly int[] cut = new int[5];
    double scale, origin;
    public int WeakCuts { get; private set; }

    public LineLayout(Bitmap source, int skip)
    {
        ink = new int[source.Width];
        top = source.Height; left = source.Width;
        Measure(source, skip);
        if (right <= left || bottom <= top) return;
        int em = bottom - top;
        gaps.Add(left);
        for (int i = left + 1; i < right; i++)
        {
            if (ink[i] > 0) continue;
            int a = i;
            while (i < right && ink[i] == 0) i++;
            gaps.Add((a + i) / 2);
        }
        gaps.Add(right);
        PreferFullCharacters(em);
        // Find one common scale and alignment for all four panels before
        // moving each seam onto its closest inter-character gap.
        double start = Math.Min(2, Math.Min(152d / source.Height, Math.Min(86d / em, 662d / (right - left))));
        double best = double.MaxValue;
        int[] trial = new int[5];
        trial[0] = left; trial[4] = right;
        for (int zoom = 0; zoom <= 10; zoom++)
        {
            double z = start * (1 - zoom * .022);
            for (int shift = -36; shift <= 36; shift += 2)
            {
                double at = (Strip.W - z * (left + right)) / 2 + shift;
                if (at + z * left < Pad || at + z * right > Strip.W - Pad) continue;
                double cost = shift * shift * .032 + zoom * zoom * 1.6;
                for (int i = 1; i < 4; i++)
                {
                    double ideal = (i * Part - at) / z;
                    if (ideal <= left) { trial[i] = left; continue; }
                    if (ideal >= right) { trial[i] = right; continue; }
                    int near = Nearest(ideal);
                    double distance = Math.Abs(near - ideal) * z;
                    if (distance > Math.Min(48, em * z * .74))
                    {
                        // Joined lettering: prefer the least occupied column to a fixed pixel cut.
                        int lo = Math.Max(left + 1, (int)(ideal - 28 / z));
                        int hi = Math.Min(right - 1, (int)(ideal + 28 / z));
                        int chosen = (int)ideal;
                        double score = double.MaxValue;
                        for (int p = lo; p <= hi; p++)
                        {
                            double scoreHere = (ink[p] + ink[p - 1]) * 8 + Math.Abs(ideal - p);
                            if (scoreHere < score) { score = scoreHere; chosen = p; }
                        }
                        near = chosen;
                        cost += 1600;
                        distance = Math.Abs(near - ideal) * z;
                    }
                    trial[i] = near;
                    cost += distance * distance;
                }
                for (int i = 0; i < 4; i++)
                {
                    double excess = (trial[i + 1] - trial[i]) * z - (Part - 2 * Pad);
                    if (excess > 0) cost += excess * excess * 2;
                }
                if (cost >= best) continue;
                best = cost; scale = z; origin = at;
                Array.Copy(trial, cut, 5);
            }
        }
        for (int i = 1; i < 4; i++) if (!gaps.Contains(cut[i])) WeakCuts++;
    }

    int Nearest(double ideal)
    {
        int j = gaps.BinarySearch((int)Math.Ceiling(ideal));
        if (j < 0) j = ~j;
        if (j <= 0) return gaps[0];
        if (j >= gaps.Count) return gaps[^1];
        return ideal - gaps[j - 1] <= gaps[j] - ideal ? gaps[j - 1] : gaps[j];
    }

    // A blank column may also separate two parts of the same Chinese character.
    // Retain gaps near a repeating full-width text grid only if the whole row fits.
    void PreferFullCharacters(int em)
    {
        if (em < 12 || right - left < em * 1.55) return;
        int span = right - left;
        var best = new List<int>();
        double lowest = .22;
        for (int count = Math.Max(2, (int)(span / (em * 1.32))); count <= Math.Min(64, Math.Ceiling(span / (em * .93))); count++)
        {
            double advance = (span + em * .09) / count;
            if (advance < em * .92 || advance > em * 1.33) continue;
            var candidate = new List<int> { left };
            double score = .4 * Math.Abs(advance / em - 1.075);
            for (int j = 1; j < count; j++)
            {
                double expected = left - em * .045 + advance * j;
                int boundary = Nearest(expected);
                double deviation = Math.Abs(boundary - expected) / advance;
                if (deviation > .16) { score = 1; break; }
                score += deviation / (count - 1);
                candidate.Add(boundary);
            }
            if (score >= lowest) continue;
            candidate.Add(right);
            lowest = score;
            best = candidate;
        }
        if (best.Count > 2) { gaps.Clear(); gaps.AddRange(best); }
    }

    internal bool CheckCellGrid(int count)
    {
        double step = (right - left) / (double)count;
        return cut.All(x => Math.Abs((x - left) / step - Math.Round((x - left) / step)) < .17);
    }

    unsafe void Measure(Bitmap source, int skip)
    {
        var rect = new Rectangle(0, 0, source.Width, source.Height);
        var data = source.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int y = skip; y < rect.Height; y++)
            {
                byte* row = (byte*)data.Scan0 + y * data.Stride;
                for (int x = 0; x < rect.Width; x++)
                {
                    byte* p = row + 4 * x;
                    if (Math.Max(p[2], Math.Max(p[1], p[0])) < 64) continue;
                    ink[x]++;
                    left = Math.Min(left, x); right = Math.Max(right, x + 1);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1);
                }
            }
        }
        finally { source.UnlockBits(data); }
    }

    public Bitmap Draw(Bitmap source)
    {
        if (right - left < 4 || bottom - top < 5 || scale <= 0) return null;
        var result = new Bitmap(Strip.W, Strip.H);
        using var g = Graphics.FromImage(result);
        g.Clear(Color.Black);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        int y = Math.Max(0, top - 2), height = Math.Min(source.Height, bottom + 2) - y;
        int h = Math.Max(1, (int)Math.Round(height * scale));
        for (int i = 0; i < 4; i++)
        {
            int a = cut[i], b = cut[i + 1];
            while (a < b && ink[a] == 0) a++;
            while (b > a && ink[b - 1] == 0) b--;
            if (a >= b) continue;
            a = Math.Max(0, a - 1); b = Math.Min(source.Width, b + 1);
            int w = Math.Clamp((int)Math.Round((b - a) * scale), 1, Part - 2 * Pad);
            int x = Math.Clamp((int)Math.Round(origin + a * scale), i * Part + Pad, (i + 1) * Part - Pad - w);
            g.DrawImage(source, new Rectangle(x, (Strip.H - h) / 2, w, h), new Rectangle(a, y, b - a, height), GraphicsUnit.Pixel);
        }
        return result;
    }
}
