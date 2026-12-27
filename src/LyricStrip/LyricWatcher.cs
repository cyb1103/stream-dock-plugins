using System.Runtime.InteropServices;

// WinEvent subscriptions are scoped to the individual QQMusic processes.
// The render loop can wait on PNG encoding and the host without blocking this thread.
sealed class LyricWatcher : IDisposable
{
    const uint Create = 0x8000, Destroy = 0x8001, Show = 0x8002, Move = 0x800B, Name = 0x800C;
    delegate void Handler(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint timestamp);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first, uint last, nint module, Handler fn, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint id, uint msg, nint wp, nint lp);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    readonly Dictionary<int, nint[]> registrations = new();
    readonly Handler callback;
    readonly Thread pump;
    readonly ManualResetEventSlim ready = new();
    readonly HashSet<nint> retry = new();
    HashSet<int> players = new();
    uint tid;
    bool busy;
    int moved, appeared;
    string lastReport = "";
    System.Windows.Forms.Timer checkAgain;
    public LyricWatcher()
    {
        callback = Handle;
        pump = new Thread(Run) { IsBackground = true, Name = "Lyric notifications" };
        pump.SetApartmentState(ApartmentState.STA);
        pump.Start();
        ready.Wait(1500);
    }

    void Handle(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint timestamp)
    {
        if (hwnd == 0 || obj != 0 || child != 0) return;
        if (evt == Destroy) { retry.Remove(hwnd); LyricVisibility.Forget(hwnd); return; }
        if (busy) return;
        try
        {
            busy = true;
            if (!Inspect(hwnd, evt) && (evt == Create || evt == Show))
            {
                // Titles and sizes can be assigned after window creation.
                if (retry.Count < 32) retry.Add(hwnd);
                if (!checkAgain.Enabled) checkAgain.Start();
            }
        }
        catch (Exception) { /* The player may have closed the window mid-event. */ }
        finally { busy = false; }
    }

    bool Inspect(nint hwnd, uint evt)
    {
        if (LyricVisibility.State(hwnd) != 0) return true;
        if (!DesktopLyric.Match(hwnd, players, out var pid, out _, out _)) return false;
        if (LyricVisibility.Park(hwnd, pid))
        {
            if (evt == Move) moved++; else appeared++;
        }
        return true;
    }

    void Refresh()
    {
        players = DesktopLyric.PlayerIds();
        foreach (int pid in registrations.Keys.Except(players).ToArray())
        {
            foreach (var token in registrations[pid]) UnhookWinEvent(token);
            registrations.Remove(pid);
        }
        foreach (int pid in players)
        {
            if (pid <= 0 || registrations.ContainsKey(pid)) continue;
            // Out-of-context, OS notifications only. Do not load anything in the player.
            var pair = new[]{SetWinEventHook(Create,Show,0,callback,(uint)pid,0,0),
                           SetWinEventHook(Move,Name,0,callback,(uint)pid,0,0)};
            if (pair.Contains(0))
            {
                foreach (var token in pair) if (token != 0) UnhookWinEvent(token);
            }
            else registrations.Add(pid, pair);
        }
        string report = $"players={players.Count}, registered={registrations.Count}, moved={moved}, appeared={appeared}";
        if (lastReport == report) return;
        lastReport = report;
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "visibility.log"), DateTime.Now + " " + report); } catch { }
    }

    void Run()
    {
        tid = GetCurrentThreadId();
        using var refresh = new System.Windows.Forms.Timer { Interval = 1500 };
        using var retryTimer = new System.Windows.Forms.Timer { Interval = 20 };
        checkAgain = retryTimer;
        retryTimer.Tick += (_, _) =>
        {
            retryTimer.Stop();
            var copy = retry.ToArray(); retry.Clear();
            foreach (var w in copy) Inspect(w, Show);
        };
        refresh.Tick += (_, _) => Refresh();
        try
        {
            refresh.Start();
            Refresh(); ready.Set();
            Application.Run();
        }
        finally
        {
            foreach (var pair in registrations.Values) foreach (var token in pair) UnhookWinEvent(token);
            GC.KeepAlive(callback);
        }
    }
    public void Dispose()
    {
        if (tid != 0 && pump.IsAlive) { PostThreadMessage(tid, 0x12, 0, 0); pump.Join(1000); }
    }
}
