using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing.Imaging;
static class DesktopLyric
{
    delegate bool Callback(nint w, nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback cb, nint data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint w, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint w, StringBuilder b, int count);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint w, [Out] int[] rect);
    [DllImport("user32.dll")] static extern int GetWindowLong(nint w, int index);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint w, nint dc, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint w, StringBuilder b, int count);

    public static HashSet<int> PlayerIds()
    {
        var ids = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName("QQMusic")) { using (p) ids.Add(p.Id); }
        return ids;
    }

    public static bool Match(nint w, HashSet<int> ids, out int pid, out int width, out int height)
    {
        width = height = 0;
        GetWindowThreadProcessId(w, out pid);
        if (!ids.Contains(pid) || (GetWindowLong(w, -20) & 0x80088) != 0x80088) return false;
        var b = new StringBuilder(128);
        GetClassName(w, b, 128);
        if (b.ToString() != "TXGuiFoundation") return false;
        b.Clear();
        GetWindowText(w, b, 128);
        string title = b.ToString();
        if (!title.Contains("歌词") && !title.Contains("Lyric", StringComparison.OrdinalIgnoreCase)) return false;
        int[] r = new int[4]; if (!GetWindowRect(w, r)) return false;
        width = r[2] - r[0]; height = r[3] - r[1];
        return width >= 300 && width <= 8192 && height >= 25 && height <= 600 && width >= height * 2.8;
    }

    public static (nint handle, int width, int height) Find(bool park = false)
    {
        var ids = PlayerIds();
        (nint handle, int width, int height) result = default;
        if (ids.Count == 0) return result;
        EnumWindows((w, d) =>
        {
            if (!IsWindowVisible(w) || !Match(w, ids, out int pid, out int width, out int height)) return true;
            if (park) LyricVisibility.Park(w, pid);
            if (result.handle == 0) result = (w, width, height);
            return park; // old and new lyric windows can coexist for part of a track change
        }, 0);
        return result;
    }

    // Never capture the desktop or a rectangle of screen coordinates.
    public static Bitmap Read(bool park = false)
    {
        var (handle, width, height) = Find(park);
        if (handle == 0) return null;

        var bmp = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        bool ok;
        using (var g = Graphics.FromImage(bmp))
        {
            var dc = g.GetHdc();
            try { ok = PrintWindow(handle, dc, 2); }
            finally { g.ReleaseHdc(dc); }
        }
        if (ok) return bmp;
        bmp.Dispose();
        return null;
    }
}
