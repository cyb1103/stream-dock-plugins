using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

static class Preview
{
    public static void Export(Dictionary<string, double> data, DateTime? time = null)
    {
        DateTime now = time ?? DateTime.Now;
        using var grid = Grid(data, now);
        grid.Save("../preview.png", ImageFormat.Png);
        using var mini = Resize(grid, 407, 167);
        mini.Save("../small.png", ImageFormat.Png);

        // Exercise the full number widths independently of current hardware values.
        double[][] cases ={
            new double[]{100,100,100,100,0,100,101,1023.9,100,100,1048576},
            new double[]{0,0,0,0,0,129,99,9.96,20,21,1024},
            new double[]{88,88,88,88,0,88,88,888,-1,82,88},
            new double[]{-1,-1,-1,-1,0,-1,-1,-1,-1,-1,-1},
            new double[]{1,11,11,1,0,11,11,0,1,0,0}
        };
        using var sheet = new Bitmap(grid.Width, grid.Height * cases.Length);
        using var g = Graphics.FromImage(sheet);
        for (int j = 0; j < cases.Length; j++)
        {
            var values = Tile.Keys.Select((k, i) => (k, value: cases[j][i])).ToDictionary(v => v.k, v => v.value);
            values["upload"] = cases[j][10];
            values["charging"] = j == 2 || j == 4 ? 1 : 0;
            using var edge = Grid(values, new DateTime(2026, 12, 27, 23, 59, 0), j % 2 == 1, j <= 1);
            g.DrawImageUnscaled(edge, 0, j * grid.Height);
        }
        Directory.CreateDirectory("../Design");
        sheet.Save("../Design/limits.png", ImageFormat.Png);
    }
    static Bitmap Resize(Bitmap source, int w, int h)
    {
        var target = new Bitmap(w, h);
        using var g = Graphics.FromImage(target);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(source, new Rectangle(0, 0, w, h));
        return target;
    }
    static Bitmap Grid(Dictionary<string, double> data, DateTime time, bool manual = false, bool game = false)
    {
        var grid = new Bitmap(814, 334);
        using var g = Graphics.FromImage(grid);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(35, 36, 35));
        for (int i = 0; i < Tile.Keys.Length; i++)
        {
            var k = Tile.Keys[i];
            using var b = Tile.Draw(k, data.GetValueOrDefault(k, -1), manual ? "MANUAL" : "AUTO", data.GetValueOrDefault("upload", -1), game, time, charging: data.GetValueOrDefault("charging") == 1);
            int x = 15 + 160 * (i % 5), y = 15 + 160 * (i / 5);
            using var mask = new GraphicsPath();
            mask.AddArc(x, y, 42, 42, 180, 90);
            mask.AddArc(x + 102, y, 42, 42, 270, 90);
            mask.AddArc(x + 102, y + 102, 42, 42, 0, 90);
            mask.AddArc(x, y + 102, 42, 42, 90, 90);
            mask.CloseFigure();
            using var brush = new TextureBrush(b);
            brush.TranslateTransform(x, y);
            g.FillPath(brush, mask);
        }
        return grid;
    }
}
