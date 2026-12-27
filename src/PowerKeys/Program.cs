using System.Drawing.Drawing2D;
using System.Net.WebSockets;
using System.Text.Json;
using System.Collections.Concurrent;

byte[] Draw(bool mouse, int level, bool charging = false)
{
    using var bmp = new Bitmap(144, 144);
    using var g = Graphics.FromImage(bmp);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    g.Clear(Color.FromArgb(14, 20, 31));
    var color = charging ? Color.FromArgb(168, 190, 120) : level < 0 ? Color.SlateGray : level <= 20 ? Color.Salmon : mouse ? Color.FromArgb(218, 192, 152) : Color.FromArgb(174, 191, 203);
    using var pen = new Pen(color, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    if (mouse)
    {
        g.DrawArc(pen, 56, 10, 32, 32, 180, 180);
        g.DrawArc(pen, 56, 22, 32, 32, 0, 180);
        foreach (int x in new[] { 56, 88 }) g.DrawLine(pen, x, 26, x, 38);
        g.DrawLine(pen, 72, 19, 72, 25);
    }
    else
    {
        g.DrawRectangle(pen, 40, 14, 64, 36);
        for (int x = 50; x <= 94; x += 11) g.DrawLine(pen, x, 25, x + 1, 25);
        g.DrawLine(pen, 57, 38, 87, 38);
    }
    bool statusOnly = charging && level < 0;
    using var font = new Font(statusOnly ? "Microsoft YaHei" : "Segoe UI", statusOnly ? 34 : 46, FontStyle.Bold, GraphicsUnit.Pixel);
    using var alignment = new StringFormat() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    g.DrawString(statusOnly ? "充电中" : level < 0 ? "--" : level + "%", font, Brushes.White, new PointF(72, 84), alignment);
    pen.Width = 10; pen.Color = Color.FromArgb(48, 59, 75);
    g.DrawLine(pen, 19, 124, 125, 124);
    pen.Color = color;
    if (charging)
    {
        pen.Width = 4;
        g.DrawLines(pen, new Point[] { new(75, 113), new(65, 124), new(79, 124), new(69, 135) });
    }
    else if (level > 0) g.DrawLine(pen, 19, 124, 19 + 106 * level / 100f, 124);
    using var stream = new MemoryStream();
    bmp.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
    return stream.ToArray();
}
if (args.Length == 0) return;
if (args[0] == "--battery-status")
{
    var direct = await Receiver.Read(true, debug: true);
    Console.WriteLine($"Direct: {direct}");
    if (direct.Percent < 0)
    {
        var summary = await Receiver.Read(true, debug: true, summary: true);
        Console.WriteLine($"Summary: {summary}");
    }
    return;
}
if (args[0] == "--assets")
{
    using var samples = new Bitmap(576, 144);
    using var g = Graphics.FromImage(samples);
    int x = 0;
    foreach (var (mouse, value, charging) in new[] { (true, 64, false), (false, 82, false), (true, -1, true), (true, 18, false) })
    {
        using var stream = new MemoryStream(Draw(mouse, value, charging));
        using var img = new Bitmap(stream);
        g.DrawImageUnscaled(img, x, 0);
        x += 144;
    }
    samples.Save("../preview.png", System.Drawing.Imaging.ImageFormat.Png);
    foreach (bool m in new[] { true, false })
    {
        var n = -1;
        Console.WriteLine($"{(m ? "Mouse" : "Keyboard")} {n}");
        File.WriteAllBytes(m ? "mouse.png" : "keyboard.png", Draw(m, n));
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
    var visible = new ConcurrentDictionary<string, bool>();
    using var refresh = new SemaphoreSlim(0, 1);
    using var stop = new CancellationTokenSource();
    async Task Update()
    {
        long nextRead = 0;
        while (!stop.IsCancellationRequested)
        {
            bool requested = await refresh.WaitAsync(TimeSpan.FromSeconds(visible.Values.Contains(true) ? 2 : 60), stop.Token);
            bool changed = visible.Values.Contains(true) && Receiver.MouseChanged();
            bool all = requested || Environment.TickCount64 >= nextRead;
            if (!all && !changed) continue;
            if (all) nextRead = Environment.TickCount64 + 60000;
            await Task.Delay(150, stop.Token);
            foreach (var group in visible.ToArray().GroupBy(x => x.Value))
            {
                if (!all && !group.Key) continue;
                var result = await Receiver.ReadWithRetry(group.Key);
                var image = "data:image/png;base64," + Convert.ToBase64String(Draw(group.Key, result.Percent, result.Charging));
                foreach (var item in group)
                    if (visible.TryGetValue(item.Key, out var m) && m == group.Key)
                        await Send(new { @event = "setImage", context = item.Key, payload = new { image, target = 0 } });
            }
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
                case "keyDown":
                    visible[id] = e.GetProperty("action").GetString().EndsWith(".mouse");
                    if (refresh.CurrentCount == 0) refresh.Release();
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
