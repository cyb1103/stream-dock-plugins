using System.IO.MemoryMappedFiles;
using System.Text.RegularExpressions;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
static class Metrics
{
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx([In, Out] uint[] data);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr handle);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr handle, [Out] uint[] rates);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr handle, [Out] ulong[] memory);

    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr handle, uint sensor, out uint temperature);
    static double PackageTemp()
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting("AIDA64_SensorValues", MemoryMappedFileRights.Read);
            using var view = map.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);
            using var reader = new StreamReader(view);
            var xml = reader.ReadToEnd().Split((char)0)[0];
            foreach (string id in new[] { "TCPUPKG", "TCPU" })
            {
                var match = Regex.Match(xml, "<temp><id>" + id + "</id><label>[^<]*</label><value>([0-9]+)</value>");
                if (int.TryParse(match.Groups[1].Value, out int temp) && temp > 0 && temp < 130) return temp;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return -1;
    }
    static IntPtr gpu;
    static long lastIdle, lastTotal, lastTick;
    static Dictionary<string, (long rx, long tx)> old = new();
    static Metrics()
    {
        try { if (nvmlInit_v2() == 0) nvmlDeviceGetHandleByIndex_v2(0, out gpu); } catch (DllNotFoundException) { }
    }
    public static Dictionary<string, double> Sample()
    {
        var d = new Dictionary<string, double>();
        if (GetSystemTimes(out long idle, out long k, out long u))
        {
            var total = k + u;
            if (lastTotal > 0 && total > lastTotal) d["cpu"] = 100 - 100d * (idle - lastIdle) / (total - lastTotal);
            lastIdle = idle; lastTotal = total;
        }
        uint[] ram = new uint[16]; ram[0] = 64;
        if (GlobalMemoryStatusEx(ram)) d["ram"] = ram[1];
        d["cpuTemp"] = PackageTemp();
        if (gpu != IntPtr.Zero)
        {
            if (nvmlDeviceGetTemperature(gpu, 0, out var temp) == 0 && temp < 130) d["gpuTemp"] = temp;
            var util = new uint[2]; var mem = new ulong[3];
            if (nvmlDeviceGetUtilizationRates(gpu, util) == 0) d["gpu"] = util[0];
            if (nvmlDeviceGetMemoryInfo(gpu, mem) == 0 && mem[0] > 0) d["vram"] = 100d * mem[2] / mem[0];
        }
        long tick = Environment.TickCount64, rx = 0, tx = 0;
        var next = new Dictionary<string, (long, long)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)) continue;
            try
            {
                var s = nic.GetIPStatistics();
                next[nic.Id] = (s.BytesReceived, s.BytesSent);
                if (old.TryGetValue(nic.Id, out var prev))
                {
                    rx += Math.Max(0, s.BytesReceived - prev.rx);
                    tx += Math.Max(0, s.BytesSent - prev.tx);
                }
            }
            catch (NetworkInformationException) { }
        }
        if (lastTick > 0 && tick > lastTick && next.Count > 0)
        {
            d["down"] = rx * 1000d / (tick - lastTick) / 1024;
            d["up"] = tx * 1000d / (tick - lastTick) / 1024;
        }
        old = next; lastTick = tick;
        return d;
    }
}
