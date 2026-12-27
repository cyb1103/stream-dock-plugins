using Microsoft.Win32.SafeHandles;
using Microsoft.Win32;
using System.Runtime.InteropServices;

static class Receiver
{
    public readonly record struct Reading(int Percent, bool Charging = false)
    {
        public bool Available => Percent >= 0 || Charging;
    }
    static readonly Reading Unknown = new(-1);
    const string Cable = @"\\?\HID#VID_369B&PID_0163&";
    const string Dongle = @"\\?\HID#VID_369B&PID_0184&";
    const string Keyboard = @"\\?\HID#VID_320F&PID_5048&MI_01&";
    static readonly Guid Hid = new("4d1e55b2-f16f-11cf-88cb-001111000030");
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    static extern int CM_Get_Device_Interface_List_SizeW(out uint size, in Guid id, IntPtr device, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(in Guid id, IntPtr device, [Out] char[] buffer, uint size, uint flags);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, [Out] ushort[] caps);

    // PRESENT (flags=0) excludes disconnected devices retained in the registry.
    static string[] Connected()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (CM_Get_Device_Interface_List_SizeW(out var size, in Hid, IntPtr.Zero, 0) != 0) break;
            var buffer = new char[size];
            if (CM_Get_Device_Interface_ListW(in Hid, IntPtr.Zero, buffer, size, 0) == 0)
                return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            // A new interface may have arrived between the size and list calls.
        }
        return null;
    }

    static string[] KnownPaths()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceClasses\" + Hid.ToString("B"));
        return (key?.GetSubKeyNames() ?? Array.Empty<string>())
            .Where(n => n.StartsWith("##?#HID#", StringComparison.OrdinalIgnoreCase))
            .Select(n => @"\\?\" + n[4..]).ToArray();
    }

    static bool Matches(string path, string prefix) => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    // Called by the single update loop only while the mouse tile is visible.
    // Listing Windows interfaces does not send battery requests to either device.
    static long nextCheck;
    static int lastConnections = -1;
    public static bool MouseChanged()
    {
        long now = Environment.TickCount64;
        if (now < nextCheck) return false;
        nextCheck = now + 2000;
        var paths = Connected();
        if (paths == null) return false;
        int state = (paths.Any(p => Matches(p, Cable)) ? 1 : 0) | (paths.Any(p => Matches(p, Dongle)) ? 2 : 0);
        if (state == lastConnections) return false;
        lastConnections = state;
        return true;
    }

    internal static IEnumerable<string> Candidates(string[] paths, bool mouse)
    {
        // Both Q101 interfaces stay present when charging via the PC.
        // Prefer the vendor collection, leaving system keyboard/mouse inputs alone.
        IEnumerable<string> Interfaces(string prefix, string preferred)
        {
            var matches = paths.Where(p => Matches(p, prefix)).ToArray();
            var vendor = matches.Where(p => Matches(p, prefix + preferred + "#")).ToArray();
            return vendor.Length > 0 ? vendor : matches;
        }
        if (!mouse) return Interfaces(Keyboard, "Col04");
        return Interfaces(Cable, "Col05").Concat(Interfaces(Dongle, "Col05"));
    }

    static Reading Decode(byte value) => value switch
    {
        0xbc => new Reading(-1, true),
        0xbd => new Reading(100),
        > 0 and <= 100 => new Reading(value),
        _ => Unknown
    };

    internal static Reading? MouseReport(ReadOnlySpan<byte> r)
    {
        if (r.Length != 64 || r[0] != 0xa1 || r[1] != 2) return null;
        // A0 02 25 (the Q101 web driver) replies directly with A1 02 25 xx.
        if (r[2] == 0x25) return Decode(r[3]);
        // Older firmware can instead return the full A1 02 04 ... 02 25 xx report.
        if (r[2] != 4) return null;
        for (int i = 3; i + 2 < r.Length; i++)
            if (r[i] == 2 && r[i + 1] == 0x25) return Decode(r[i + 2]);
        return null;
    }

    internal static Reading Combine(Reading usb, Reading wireless)
    {
        if (usb.Percent >= 0) return usb;
        if (usb.Charging && wireless.Percent >= 0) return new Reading(wireless.Percent, true);
        return usb.Charging ? usb : wireless;
    }

    static async Task<Reading> Query(IEnumerable<string> paths, bool mouse, bool summary, bool debug)
    {
        foreach (var path in paths)
        {
            try
            {
                using var h = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.Asynchronous);
                if (!HidD_GetPreparsedData(h, out var p)) continue;
                var c = new ushort[32];
                try { if (HidP_GetCaps(p, c) != 0x110000) continue; }
                finally { HidD_FreePreparsedData(p); }
                if (c[1] != (mouse ? 0xffa0 : 0xff1c) || c[0] != (mouse ? 2 : 0x92) || c[2] != 64 || c[3] != 64) continue;
                using var f = new FileStream(h, FileAccess.ReadWrite, 1, true);
                var q = new byte[64];
                var r = new byte[64];
                if (mouse) { q[0] = 0xa0; q[1] = 2; if (!summary) q[2] = 0x25; }
                else { q[0] = 4; q[3] = 26; }
                using var timeout = new CancellationTokenSource(1200);
                await f.WriteAsync(q, timeout.Token);
                while (await f.ReadAsync(r, timeout.Token) == 64)
                {
                    if (!mouse && r.AsSpan(0, 4).SequenceEqual(q.AsSpan(0, 4)) && r[7] == 1 && r[8] <= 100) return new Reading(r[8]);
                    if (mouse && MouseReport(r) is Reading value)
                    {
                        if (debug) Console.WriteLine((Matches(path, Cable) ? "USB " : "2.4 GHz ") + value);
                        if (value.Available) return value;
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                if (debug) Console.WriteLine(ex.GetType().Name);
            }
        }
        return Unknown;
    }

    public static async Task<Reading> Read(bool mouse, bool debug = false, bool summary = false)
    {
        var paths = Candidates(Connected() ?? KnownPaths(), mouse).ToArray();
        if (!mouse) return await Query(paths, false, false, debug);
        // If the radio reports a percentage during USB charging, show both.
        // Probe both independently, never reuse an old wireless reading as current.
        var usb = Query(paths.Where(p => Matches(p, Cable)), true, summary, debug);
        var radio = Query(paths.Where(p => Matches(p, Dongle)), true, summary, debug);
        return Combine(await usb, await radio);
    }

    public static async Task<Reading> ReadWithRetry(bool mouse)
    {
        var result = await Read(mouse);
        if (result.Percent >= 0) return result;
        if (result.Charging)
        {
            // Some receivers support only the summary report. Try that once,
            // retaining the live USB status even if the radio is asleep.
            var radio = Candidates(Connected() ?? KnownPaths(), true).Where(p => Matches(p, Dongle));
            var extra = await Query(radio, true, true, false);
            return Combine(result, extra);
        }
        if (mouse) await Task.Delay(400); // Allow the radio to reconnect after unplugging.
        return await Read(mouse, summary: true);
    }
}
