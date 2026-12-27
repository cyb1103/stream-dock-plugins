using System.Runtime.InteropServices;

// Restrict positioning to verified QQ Music lyric overlays, without changing focus.
static class LyricVisibility
{
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int metric);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint w, [Out] int[] rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint w, nint after, int x, int y, int width, int height, uint flags);
    const uint KeepSizeAndFocus = 0x0001 | 0x0004 | 0x0010 | 0x0400;
    static readonly Dictionary<nint, (int pid, int x, int y)> saved = new();
    static bool closing;

    public static int State(nint handle)
    {
        var box = new int[4];
        if (!GetWindowRect(handle, box)) return -1;
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
        return box[0] >= left + GetSystemMetrics(78) || box[1] >= top + GetSystemMetrics(79) || box[2] <= left || box[3] <= top ? 1 : 0;
    }

    public static void Forget(nint handle)
    {
        lock (saved) saved.Remove(handle);
    }

    public static bool Park(nint handle, int pid)
    {
        lock (saved)
        {
            if (closing || handle == 0 || State(handle) != 0) return false;
            var box = new int[4]; if (!GetWindowRect(handle, box)) return false;
            if (!SetWindowPos(handle, 0, GetSystemMetrics(76) + GetSystemMetrics(78) + 96, box[1], 0, 0, KeepSizeAndFocus)) return false;
            if (!saved.TryGetValue(handle, out var previous) || previous.pid != pid)
                saved[handle] = (pid, box[0], box[1]);
            return true;
        }
    }

    public static void Restore()
    {
        lock (saved)
        {
            if (closing) return;
            closing = true;
            if (saved.Count == 0) return;
            var ids = DesktopLyric.PlayerIds();
            foreach (var (owner, pos) in saved)
            {
                if (State(owner) != 1 || !DesktopLyric.Match(owner, ids, out var pid, out _, out _) || pid != pos.pid) continue;
                int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
                int x = pos.x, y = pos.y;
                if (x < left || x >= left + GetSystemMetrics(78) || y < top || y >= top + GetSystemMetrics(79)) { x = 40; y = 40; }
                SetWindowPos(owner, 0, x, y, 0, 0, KeepSizeAndFocus);
            }
            saved.Clear();
        }
    }
}
