using System.Net.WebSockets;
using System.Text.Json;
using System.Collections.Concurrent;
using System.Drawing.Imaging;

static void Map(Dictionary<string, double> d)
{
    d["focus"] = d.GetValueOrDefault("down", -1);
    d["upload"] = d.GetValueOrDefault("up", -1);
    d["down"] = d.GetValueOrDefault("cpuTemp", -1);
    d["up"] = d.GetValueOrDefault("gpuTemp", -1);
}
if (args.Length == 0) return;
if (args[0] == "--thermal-background")
{
    using var bg = Tile.SystemMonitorBackground();
    Directory.CreateDirectory("Design");
    bg.Save("Design/Ryzen.png", ImageFormat.Png);
    return;
}
if (args[0] == "--assets")
{
    // Store screenshots use fixed example data and never open attached devices.
    Preview.Export(new Dictionary<string, double>
    {
        ["cpu"] = 24,
        ["gpu"] = 38,
        ["ram"] = 42,
        ["vram"] = 27,
        ["down"] = 53,
        ["up"] = 47,
        ["focus"] = 872,
        ["upload"] = 52.7,
        ["mouse"] = 64,
        ["keyboard"] = 82
    }, new DateTime(2026, 5, 16, 10, 28, 0));
    foreach (var k in Tile.Keys)
    {
        using var icon = Tile.Draw(k, -1, placeholder: true);
        icon.Save(k + ".png", ImageFormat.Png);
    }
    return;
}
if (args[0] == "--preview")
{
    Metrics.Sample();
    await Task.Delay(1100);
    var sample = Metrics.Sample();
    var mouse = await Receiver.ReadWithRetry(true);
    sample["mouse"] = mouse.Percent;
    sample["charging"] = mouse.Charging ? 1 : 0;
    sample["keyboard"] = (await Receiver.ReadWithRetry(false)).Percent;
    GameMode.Test(); Map(sample);
    Console.WriteLine(JsonSerializer.Serialize(sample));
    Preview.Export(sample);
    foreach (var k in Tile.Keys)
    {
        using var icon = Tile.Draw(k, -1, placeholder: true);
        icon.Save(k + ".png", ImageFormat.Png);
    }

    return;
}
try
{
    string Arg(string name) => args[Array.IndexOf(args, "-" + name) + 1];
    using var ws = new ClientWebSocket();
    await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{int.Parse(Arg("port"))}"), default);
    Task Send(object msg) => ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(msg)), WebSocketMessageType.Text, true, default);
    await Send(new { @event = Arg("registerEvent"), uuid = Arg("pluginUUID") });
    var visible = new ConcurrentDictionary<string, string>();
    int mode = 0;
    int force = 1;
    using var stop = new CancellationTokenSource();
    async Task Update()
    {
        long nextMouse = 0, nextKeyboard = 0;
        var battery = new Dictionary<string, int>();
        // Cache the most recent artwork for each key, while still sending the current
        // image to any newly visible host context.
        var cache = new Dictionary<string, (double n, double up, long clock, bool manual, bool gaming, bool charging, string image)>();
        Task<Receiver.Reading> mouseReading = null, keyboardReading = null;
        bool mouseCharging = false;
        while (!stop.IsCancellationRequested)
        {
            if (visible.IsEmpty) { await Task.Delay(500, stop.Token); continue; }
            int current = Volatile.Read(ref mode);
            bool game = GameMode.Active(current);
            long now = Environment.TickCount64;
            var keys = visible.ToArray();
            if (mouseReading?.IsCompleted == true)
            {
                var result = await mouseReading;
                battery["mouse"] = result.Percent; mouseCharging = result.Charging; mouseReading = null;
            }
            if (keyboardReading?.IsCompleted == true) { battery["keyboard"] = (await keyboardReading).Percent; keyboardReading = null; }
            if (Interlocked.Exchange(ref force, 0) == 1) nextMouse = nextKeyboard = 0;
            if (mouseReading == null && keys.Any(item => item.Value == "mouse"))
            {
                bool changed = Receiver.MouseChanged();
                if (changed || now >= nextMouse)
                {
                    mouseReading = Receiver.ReadWithRetry(true);
                    nextMouse = now + 60000;
                }
            }
            if (keyboardReading == null && now >= nextKeyboard && keys.Any(item => item.Value == "keyboard"))
            {
                keyboardReading = Receiver.ReadWithRetry(false);
                nextKeyboard = now + 60000;
            }
            var data = Metrics.Sample();
            Map(data);
            foreach (var pair in battery) data[pair.Key] = pair.Value;
            var time = DateTime.Now;
            foreach (var item in keys)
            {
                var key = item.Value;
                bool charging = key == "mouse" && mouseCharging;
                bool clock = key == "clock", manual = clock && current != 0, gaming = clock && game;
                long minute = clock ? time.Ticks / TimeSpan.TicksPerMinute : 0;
                double n = data.GetValueOrDefault(key, -1);
                double up = key == "focus" ? data.GetValueOrDefault("upload", -1) : -1;
                if (key != "focus" && n >= 0) n = Math.Round(n);
                if (!cache.TryGetValue(key, out var hit) || hit.n != n || hit.up != up ||
                   hit.clock != minute || hit.manual != manual || hit.gaming != gaming || hit.charging != charging)
                {
                    using var b = Tile.Draw(key, n, manual ? "MANUAL" : "AUTO", up, gaming, time, charging: charging);
                    hit = (n, up, minute, manual, gaming, charging, Tile.Url(b));
                    cache[key] = hit;
                }
                await Send(new { @event = "setImage", context = item.Key, payload = new { image = hit.image, target = 0 } });
            }
            for (int i = 0; i < (game ? 12 : 4) && current == Volatile.Read(ref mode) && Volatile.Read(ref force) == 0; i++) await Task.Delay(250, stop.Token);
        }
    }
    async Task Listen()
    {
        var buf = new byte[65536];
        while (ws.State == WebSocketState.Open)
        {
            using var data = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(new ArraySegment<byte>(buf), default);
                if (result.MessageType == WebSocketMessageType.Close) return;
                data.Write(buf, 0, result.Count);
            } while (!result.EndOfMessage);
            using var doc = JsonDocument.Parse(data.ToArray());
            var e = doc.RootElement;
            if (!e.TryGetProperty("context", out var ctx) || !e.TryGetProperty("event", out var ev)) continue;
            var id = ctx.GetString();
            switch (ev.GetString())
            {
                case "willDisappear": visible.TryRemove(id, out _); break;
                case "willAppear":
                    var k = e.GetProperty("action").GetString().Split('.').Last();
                    if (Tile.Keys.Contains(k)) visible[id] = k;
                    break;
                case "keyDown":
                    if (visible.GetValueOrDefault(id) == "clock") Volatile.Write(ref mode, (mode + 1) % 3);
                    else Interlocked.Exchange(ref force, 1);
                    break;
            }
        }
    }
    try { await await Task.WhenAny(Listen(), Update()); } catch (WebSocketException) { } finally { stop.Cancel(); }


}
catch (Exception ex)
{
    try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "last-error.log"), DateTime.Now + " " + ex.GetType().Name); } catch { }
}
