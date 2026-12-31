using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Diagnostics;

Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
if (args.Contains("--benchmark"))
{
    using var raw = Strip.Message("你明明知道街灯慢慢亮起", true);
    for (int i = 0; i < 50; i++) LineLayout.Analyze(raw, 0);
    var watch = Stopwatch.StartNew();
    for (int i = 0; i < 1500; i++) LineLayout.Analyze(raw, 0);
    Console.WriteLine($"seam analysis: {watch.Elapsed.TotalMilliseconds / 1500:F3} ms per frame");
    watch.Restart();
    for (int i = 0; i < 200; i++) { using var output = LineLayout.Analyze(raw, 0).Draw(raw); }
    Console.WriteLine($"seam analysis and drawing: {watch.Elapsed.TotalMilliseconds / 200:F3} ms per frame");
    int cases = 0, pass = 0;
    foreach (var text in new[] { "你明明知道街灯慢慢亮起", "林明树叶你我他她们听歌", "明明朗朗我们歌唱星河灿烂", "好呀这首歌跟着向前走啊" })
    {
        for (int n = 2; n <= text.Length; n++)
        {
            using var sample = Strip.Message(text[..n], true);
            var layout = LineLayout.Analyze(sample, 0);
            cases++;
            if (layout.CheckCellGrid(n) && layout.WeakCuts == 0) pass++;
            else Console.WriteLine("Check length " + n);
        }
    }
    Console.WriteLine($"Chinese grid: {pass}/{cases}");
    return;
}
if (args.Contains("--assets")) { Strip.Assets(); return; }
if (args.Contains("--probe"))
{
    AppDomain.CurrentDomain.ProcessExit += (_, _) => LyricVisibility.Restore();
    var win = DesktopLyric.Find();
    if (win.handle == 0) { Console.WriteLine("No source"); return; }
    try
    {
        using var watcher = new LyricWatcher();
        DesktopLyric.Find(true);
        await Check();
        Console.WriteLine($"offscreen={LyricVisibility.State(win.handle) == 1}");
    }
    finally { LyricVisibility.Restore(); }
    return;
}
if (args.Contains("--check")) { await Check(); return; }
static async Task Check()
{
    var motion = new ScrollState();
    byte[][] previous = new byte[4][];
    int frames = 0, changes = 0, active = 0, weak = 0, original = 0;
    var watch = Stopwatch.StartNew();
    for (int j = 0; j < 20; j++)
    {
        using var raw = DesktopLyric.Read();
        if (raw == null) continue;
        var layout = LineLayout.Analyze(raw, raw.Height / 4, motion);
        weak += layout.WeakCuts;
        using var frame = layout.Draw(raw);
        if (frame != null)
        {
            frames++;
            for (int y = 0; y < 112; y += 2) for (int x = 0; x < 704; x += 2)
                {
                    var c = frame.GetPixel(x, y);
                    if (c.B > c.R + 50 || c.R > c.B + 50) original++;
                    if ((x % 176 < 8 || x % 176 >= 168) && c.GetBrightness() > 0) throw new InvalidDataException("Occupied seam");
                }
            for (int i = 0; i < 4; i++)
            {
                var png = Strip.Slice(frame, i);
                if (previous[i] != null && !png.SequenceEqual(previous[i])) changes++;
                previous[i] = png;
                if (png.Length > 650) active |= 1 << i;
            }
        }
        await Task.Delay(200);
    }
    Console.WriteLine($"frames={frames}/20, segment updates={changes}, active mask={active:X}, ms={watch.ElapsedMilliseconds}, weak={weak}, colored={original}");
    return;
}
if (args.Length == 0) return;

using var ws = new ClientWebSocket();
using var stop = new CancellationTokenSource();
var visible = new ConcurrentDictionary<string, (int part, long generation)>();
var firstAppearance = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
long generation = 0;
string Arg(string name) => args[Array.IndexOf(args, "-" + name) + 1];
Task Send(object msg) => ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(msg)), WebSocketMessageType.Text, true, stop.Token);
async Task Listen()
{
    var buffer = new byte[32768];
    while (!stop.IsCancellationRequested && ws.State == WebSocketState.Open)
    {
        using var stream = new MemoryStream();
        WebSocketReceiveResult read;
        do
        {
            read = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), stop.Token);
            if (read.MessageType == WebSocketMessageType.Close || stream.Length > 4 * 1024 * 1024) return;
            stream.Write(buffer, 0, read.Count);
        } while (!read.EndOfMessage);
        using var doc = JsonDocument.Parse(stream.ToArray());
        var e = doc.RootElement;
        if (!e.TryGetProperty("context", out var ctx) || !e.TryGetProperty("event", out var ev)) continue;
        string id = ctx.GetString();
        switch (ev.GetString())
        {
            case "willDisappear": visible.TryRemove(id, out _); break;
            case "willAppear":
                if (!e.TryGetProperty("action", out var action)) break;
                for (int i = 0; i < 4; i++)
                {
                    if (action.GetString() != $"io.github.cyb1103.lyricstrip.part{i + 1}") continue;
                    visible[id] = (i, ++generation);
                    firstAppearance.TrySetResult();
                    break;
                }
                break;
            default:
                if (visible.TryGetValue(id, out var knob)) Knobs.Handle(knob.part, e);
                break;
        }
    }
}

async Task Render()
{
    // Do not touch the QQ Music overlay until a configured action first appears.
    await firstAppearance.Task.WaitAsync(stop.Token);
    stop.Token.ThrowIfCancellationRequested();
    using var watcher = new LyricWatcher();
    var sent = new Dictionary<string, (long generation, byte[] bytes)>();
    var motion = new ScrollState();
    int empty = 0;
    string lastState = "";
    void Report(string state)
    {
        if (state == lastState) return;
        lastState = state;
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "status.log"), DateTime.Now + " " + state); } catch { }
    }
    using var idle = Strip.Message("请点亮 QQ 音乐的「词」");
    using var waiting = Strip.Message("等待下一句");
    while (!stop.IsCancellationRequested)
    {
        if (visible.IsEmpty)
        {
            DesktopLyric.Find(true);
            sent.Clear(); empty = 0; motion.Reset();
            Report("waiting for lyric page");
            await Task.Delay(350, stop.Token);
            continue;
        }
        using var source = DesktopLyric.Read(true);
        using var live = Strip.Compose(source, motion);
        if (live == null && source != null && ++empty <= 4)
        {
            await Task.Delay(200, stop.Token); continue;
        }
        if (live != null) empty = 0;
        else motion.Reset();
        var frame = live ?? (source == null ? idle : waiting);
        var parts = new byte[4][];
        foreach (var stale in sent.Keys.Where(id => !visible.ContainsKey(id)).ToArray()) sent.Remove(stale);
        foreach (var (id, key) in visible.ToArray().OrderBy(pair => pair.Value.part))
        {
            var png = parts[key.part] ??= Strip.Slice(frame, key.part);
            if (sent.TryGetValue(id, out var old) && old.generation == key.generation && old.bytes.AsSpan().SequenceEqual(png)) continue;
            if (!visible.TryGetValue(id, out var current) || current != key) continue;
            string image = "data:image/png;base64," + Convert.ToBase64String(png);
            await Send(new { @event = "setImage", context = id, payload = new { image, target = 0 } });
            sent[id] = (key.generation, png);
        }
        string signal = live != null ? "live" : source == null ? "window unavailable" : "waiting";
        Report($"QQMusic: {signal}, segments sent: {sent.Count}");
        await Task.Delay(source == null ? 1000 : 200, stop.Token);
    }
}
Task session = Task.CompletedTask;
void OnProcessExit(object sender, EventArgs e)
{
    // Emergency shutdown can happen before the normal async cleanup completes.
    try
    {
        stop.Cancel();
        // The runtime can already be shutting down its worker threads.
        session.Wait(TimeSpan.FromSeconds(3));
    }
    catch (Exception) { /* The regular session path reports failures. */ }
    finally { LyricVisibility.Restore(); }
}
AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
try
{
    await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{int.Parse(Arg("port"))}"), stop.Token);
    await Send(new { @event = Arg("registerEvent"), uuid = Arg("pluginUUID") });
    var renderer = Render();
    session = renderer;
    var listener = Listen();
    session = Task.WhenAll(listener, renderer);
    await Task.WhenAny(listener, renderer);
    stop.Cancel();
    // Render owns the watcher. Join both loops before restoring the overlay.
    await session;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    // Normal host disconnect or process shutdown.
}
catch (Exception ex)
{
    // Diagnostics include only the error class, never the window content.
    try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "status.log"), DateTime.Now + " " + ex.GetType().Name); } catch { }
}
finally
{
    AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
    stop.Cancel();
    LyricVisibility.Restore();
}
