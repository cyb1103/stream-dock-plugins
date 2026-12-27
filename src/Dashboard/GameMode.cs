using System.Diagnostics;
using System.Runtime.InteropServices;
static class GameMode
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    static readonly string[] Folders = { @"\steamapps\common\", @"\Epic Games\", @"\XboxGames\", @"\Riot Games\", @"\WeGameApps\", @"\Games\", @"\GOG Galaxy\Games\", @"\Battle.net\Games\", @"\游戏\" };
    static readonly string[] Games = { "cs2", "dota2", "GenshinImpact", "YuanShen", "StarRail", "League of Legends", "Overwatch", "TslGame", "Minecraft.Windows", "Wow", "GTA5", "GTA5_Enhanced", "r5apex", "FortniteClient-Win64-Shipping", "VALORANT-Win64-Shipping", "Cyberpunk2077", "eldenring", "Hearthstone", "Diablo IV", "Destiny2" };
    public static bool Detect(string name, string path, bool exclusive)
    {
        if (name.EndsWith("launcher", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Editor", StringComparison.OrdinalIgnoreCase) ||
        new[] { "explorer", "steam", "steamwebhelper", "msedge", "chrome", "firefox", "vlc", "mpv", "StreamDock", "WeGame", "Battle.net", "UnrealEditor", "EpicWebHelper", "RiotClientServices" }.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        return exclusive || Games.Contains(name, StringComparer.OrdinalIgnoreCase) || name.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase) || Folders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase));
    }
    public static bool Active(int mode)
    {
        if (mode != 0) return mode == 1;
        bool exclusive = SHQueryUserNotificationState(out int state) == 0 && state == 3;
        GetWindowThreadProcessId(GetForegroundWindow(), out int pid);
        if (pid <= 0) return false;
        try
        {
            using var app = Process.GetProcessById(pid);
            var name = app.ProcessName;
            if (Detect(name, "", exclusive)) return true;
            return Detect(name, app.MainModule?.FileName ?? "", false);
        }
        catch (Exception) { return exclusive; }
    }
    public static void Test()
    {
        if (!Detect("example", @"D:\SteamLibrary\steamapps\common\example\app.exe", false)
        || !Detect("cs2", "", false) || !Detect("unknown", "", true) || Detect("msedge", "", true)
        || Detect("EpicGamesLauncher", @"D:\Epic Games\Launcher.exe", false) || Detect("notepad", "", false)
        || !Active(1) || Active(2)) throw new Exception("mode test failed");
        Console.WriteLine("Game checks passed. Current automatic detection: " + Active(0));
    }
}
