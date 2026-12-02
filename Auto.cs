using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace PanelPilot;

// Profile per app and OLED care. Saved in %APPDATA%\PanelPilot\auto.json.
sealed class AppRule
{
    public string Match { get; set; } = "";     // a process name without .exe, or "steam" for any game under steamapps\common
    public string Profile { get; set; } = "";
}

sealed class AutoState
{
    public bool AppRulesOn { get; set; } = true;
    public List<AppRule> Rules { get; set; } = new();
    public string DefaultProfile { get; set; } = "Desktop";   // applied when no rule matches; "" leaves the monitor as it is
    public bool DimOn { get; set; } = false;
    public int DimAfterMin { get; set; } = 5;
    public int DimTo { get; set; } = 10;
    public int? DimmedFrom { get; set; }                       // set while dimmed, so a crash still restores the brightness
    public int? LastCleanHours { get; set; }                   // panel hours when pixel cleaning was last marked done
    public int CleanEvery { get; set; } = 1000;

    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PanelPilot", "auto.json");
    public static AutoState Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AutoState>(File.ReadAllText(FilePath)) ?? new(); } catch { }
        return new();
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

// What the engine sees about the running apps: process names (lower case) and whether a Steam game runs.
sealed record Running(HashSet<string> Names, bool SteamGame);

static class Auto
{
    public const int PcInput = 0x0F;   // DisplayPort; nothing is changed while the monitor shows another input

    public static string Label(AppRule r) => r.Match == "steam" ? "Any Steam game" : r.Match;

    // First rule (in list order) whose app is running; null when none.
    public static AppRule Pick(AutoState s, Running run) =>
        s.Rules.FirstOrDefault(r => r.Match == "steam" ? run.SteamGame : run.Names.Contains(r.Match.ToLowerInvariant()));

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, System.Text.StringBuilder s, ref int size);
    static readonly Dictionary<int, bool> steamCache = new();

    public static Running Snapshot(bool wantSteam)
    {
        var names = new HashSet<string>();
        bool steam = false;
        var alive = new HashSet<int>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                names.Add(p.ProcessName.ToLowerInvariant());
                if (!wantSteam || steam) continue;
                alive.Add(p.Id);
                if (!steamCache.TryGetValue(p.Id, out bool isGame))
                {
                    isGame = false;
                    IntPtr h = OpenProcess(0x1000, false, p.Id);   // PROCESS_QUERY_LIMITED_INFORMATION
                    if (h != IntPtr.Zero)
                    {
                        var sb = new System.Text.StringBuilder(1024); int n = sb.Capacity;
                        if (QueryFullProcessImageName(h, 0, sb, ref n)) isGame = sb.ToString().Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
                        CloseHandle(h);
                    }
                    steamCache[p.Id] = isGame;
                }
                if (isGame) steam = true;
            }
        }
        if (wantSteam) foreach (var pid in steamCache.Keys.Where(k => !alive.Contains(k)).ToList()) steamCache.Remove(pid);
        return new Running(names, steam);
    }

    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    public static TimeSpan IdleTime()
    {
        var i = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        return GetLastInputInfo(ref i) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - i.dwTime)) : TimeSpan.Zero;
    }

    // True while a full-screen app (a game, a full-screen video, a presentation) is in front.
    // 2026-12-01: the display-required power flag read True all the time on this PC, so it couldn't be used.
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    public static bool FullScreenBusy() => SHQueryUserNotificationState(out int st) == 0 && (st == 2 || st == 3 || st == 4);
}

// Runs every few seconds on a background thread. All monitor writes go through Ddc's allow-list.
sealed class AutoEngine
{
    public AutoState State = AutoState.Load();
    public string LastNote = "";
    public event Action Changed;
    string appliedFor;            // profile name the engine last applied ("" = default); null = not yet decided
    int busy;

    public void Tick()
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) return;
        try { TickInner(); } catch (Exception ex) { LastNote = "Auto: " + ex.Message; }
        finally { busy = 0; }
    }

    void TickInner()
    {
        var s = State;
        var idle = Auto.IdleTime();

        // Coming back: restore the brightness first, whatever the input.
        if (s.DimmedFrom is int from && idle < TimeSpan.FromSeconds(3))
        {
            if (Ddc.Set(0x10, (uint)from)) { s.DimmedFrom = null; s.Save(); LastNote = $"Welcome back: brightness {from}"; Changed?.Invoke(); }
            return;
        }
        if (s.DimmedFrom is not null) return;   // stay dimmed, change nothing else

        var run = s.AppRulesOn || s.DimOn ? Auto.Snapshot(s.AppRulesOn && s.Rules.Any(r => r.Match == "steam")) : null;
        var rule = s.AppRulesOn ? Auto.Pick(s, run) : null;

        if (s.AppRulesOn)
        {
            string want = rule?.Profile ?? s.DefaultProfile ?? "";
            if (want != appliedFor)
            {
                if (appliedFor is null && rule is null) { appliedFor = want; }   // at start, leave a hand-picked setting alone
                else if (want == "") appliedFor = want;
                else if (Ddc.Get(0x60) == Auto.PcInput)
                {
                    var p = Profiles.Load().FirstOrDefault(x => string.Equals(x.Name, want, StringComparison.OrdinalIgnoreCase));
                    if (p is not null)
                    {
                        Profiles.Apply(p);
                        LastNote = rule is null ? $"Back to {p.Name}" : $"{Auto.Label(rule)} → {p.Name}";
                        Changed?.Invoke();
                    }
                    appliedFor = want;
                }
            }
        }

        if (s.DimOn && rule is null && idle >= TimeSpan.FromMinutes(s.DimAfterMin) && !Auto.FullScreenBusy()
            && Ddc.Get(0x60) == Auto.PcInput && Ddc.Get(0x10) is int cur && cur > s.DimTo)
        {
            if (Ddc.Set(0x10, (uint)s.DimTo)) { s.DimmedFrom = cur; s.Save(); LastNote = $"Dimmed to {s.DimTo} (was {cur})"; Changed?.Invoke(); }
        }
    }

    // A profile picked by hand counts as the current choice, so the engine doesn't undo it until the running apps change.
    public void NoteManual(string profileName) => appliedFor = (Auto.Pick(State, Auto.Snapshot(State.Rules.Any(r => r.Match == "steam")))?.Profile) ?? State.DefaultProfile;

    public void RestoreNow()
    {
        if (State.DimmedFrom is int from && Ddc.Set(0x10, (uint)from)) { State.DimmedFrom = null; State.Save(); }
    }
}
