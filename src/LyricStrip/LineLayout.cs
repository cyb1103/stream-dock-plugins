using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

// One instance per render loop. Retain geometry only, never captured frames.
sealed class ScrollState
{
    Size viewport;
    public int Em { get; private set; }
    public double CenterY { get; private set; }
    public LineLayout Anchor { get; set; }
    public void Reset()
    {
        Em = 0;
        Anchor = null;
    }

    public bool Track(Size size, int left, int right, int top, int bottom)
    {
        int span = right - left, em = bottom - top;
        if (viewport != size) Reset();
        if (Em != 0)
        {
            // A gap, punctuation or a clipped tail can temporarily narrow the ink.
            // A short, centered line has actually returned to the static layout.
            bool centered = Math.Abs(left + right - size.Width) <= Math.Max(12, Em * .65);
            if (centered && span < size.Width * .72) Reset();
            else return true;
        }
        bool clipped = Math.Min(left, size.Width - right) <= em / 2;
        if (span < size.Width * .8 && !(clipped && span >= size.Width * .55)) return false;
        viewport = size;
        Em = em;
        CenterY = (top + bottom) / 2d;
        return true;
    }
}

// Find column gaps in the player's rendered glyphs. No OCR or text is stored.
sealed class LineLayout
{
    const int Part = Strip.Part, Pad = 8;
    readonly int[] ink;
    readonly Size viewport;
    readonly List<int> gaps = new();
    int top, bottom, left, right;
    readonly int[] cut = new int[5];
    double scale, origin;
    int scrollTop = -1;
    double centerY, stride;
    public int WeakCuts { get; private set; }

    LineLayout(Size size)
    {
        viewport = size;
        ink = new int[size.Width];
        top = size.Height;
        left = size.Width;
    }

    public static LineLayout Analyze(Bitmap source, int skip, ScrollState motion = null)
    {
        var row = new LineLayout(source.Size);
        row.Measure(source, skip);
        if (row.right - row.left < 4 || row.bottom - row.top < 5) return row;

        // Keep the original crop and three seams through karaoke highlighting.
        // Draw always uses the current frame. Never chain comparisons from one
        // highlight to the next: even very slow scrolling must eventually move.
        if (motion?.Anchor is { } anchor && row.SamePosition(anchor)) return anchor;
        row.Arrange(source, skip, motion);
        if (motion != null) motion.Anchor = row;
        return row;
    }

    bool SamePosition(LineLayout anchor)
    {
        if (viewport != anchor.viewport || Math.Abs(left - anchor.left) > 3 ||
            Math.Abs(right - anchor.right) > 3 || Math.Abs(top - anchor.top) > 3 ||
            Math.Abs(bottom - anchor.bottom) > 3) return false;

        // A new highlight can add or remove a few antialiased edge pixels.
        int difference = 0, total = 0;
        for (int x = 0; x < ink.Length; x++)
        {
            difference += Math.Abs(ink[x] - anchor.ink[x]);
            total += ink[x] + anchor.ink[x];
        }
        if (difference > total * .10) return false;
        if (difference == 0) return true;

        // A translated line can also have very similar column counts. Release
        // the anchor if a small horizontal shift explains the change better.
        for (int shift = -6; shift <= 6; shift++)
        {
            if (shift == 0) continue;
            int error = 0;
            int end = Math.Min(ink.Length, ink.Length - shift);
            for (int x = Math.Max(0, -shift); x < end; x++)
            {
                error += Math.Abs(ink[x] - anchor.ink[x + shift]);
                if (error * 2 >= difference) break;
            }
            if (error * 2 < difference) return false;
        }
        return true;
    }

    void Arrange(Bitmap source, int skip, ScrollState motion)
    {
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
        if (motion != null && motion.Track(source.Size, left, right, top, bottom))
        {
            ArrangeScroll(source, skip, motion);
            return;
        }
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

    void ArrangeScroll(Bitmap source, int skip, ScrollState motion)
    {
        scrollTop = skip;
        // Let each seam move half a character. The two outside panels only
        // have one moving edge, so they can take a little more of the line.
        int reach = Math.Min(source.Width / 8, (int)Math.Ceiling(motion.Em * .58));
        stride = (source.Width - 2 * reach) / 4d;
        int widest = (int)Math.Ceiling(stride) + 2 * reach + 2;
        scale = Math.Min(Math.Min(2, 152d / source.Height),
                         Math.Min(86d / motion.Em, (Part - 2 * Pad) / (double)widest));
        centerY = motion.CenterY;
        cut[0] = left;
        cut[4] = right;
        for (int i = 1; i < 4; i++)
        {
            int ideal = (int)Math.Floor(source.Width / 2d + (i - 2) * stride);
            int near = Nearest(ideal);
            if (Math.Abs(near - ideal) > reach)
            {
                // A wide word space can have its midpoint outside the search
                // interval. Prefer any clear column, then the lightest stroke.
                int lo = Math.Max(left, ideal - reach);
                int hi = Math.Min(right, ideal + reach);
                int best = int.MaxValue;
                for (int p = lo; p <= hi; p++)
                {
                    int inkAtCut = p == left || p == right ? 0 : ink[p - 1] + ink[p];
                    int cost = inkAtCut * (reach + 1) + Math.Abs(p - ideal);
                    if (cost < best) { near = p; best = cost; }
                }
                if (near > left && near < right && ink[near] > 0 && ink[near - 1] > 0) WeakCuts++;
            }
            cut[i] = near;
        }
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
        bool scrolling = scrollTop >= 0;
        int y = scrolling ? scrollTop : Math.Max(0, top - 2);
        int height = (scrolling ? source.Height : Math.Min(source.Height, bottom + 2)) - y;
        int h = Math.Max(1, (int)Math.Round(height * scale));
        int targetY = scrolling ? (int)Math.Round(Strip.H / 2d + (y - centerY) * scale) : (Strip.H - h) / 2;
        for (int i = 0; i < 4; i++)
        {
            int a = cut[i], b = cut[i + 1];
            while (a < b && ink[a] == 0) a++;
            while (b > a && ink[b - 1] == 0) b--;
            if (a >= b) continue;
            a = Math.Max(0, a - 1); b = Math.Min(source.Width, b + 1);
            int w = Math.Max(1, (int)Math.Round((b - a) * scale));
            if (!scrolling) w = Math.Min(w, Part - 2 * Pad);
            double start = scrolling
                ? (i + .5) * Part - (source.Width / 2d + (i - 1.5) * stride) * scale
                : origin;
            int x = Math.Clamp((int)Math.Round(start + a * scale), i * Part + Pad, (i + 1) * Part - Pad - w);
            g.DrawImage(source, new Rectangle(x, targetY, w, h), new Rectangle(a, y, b - a, height), GraphicsUnit.Pixel);
        }
        return result;
    }
}
