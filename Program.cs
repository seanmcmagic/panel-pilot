namespace PanelPilot;
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // PanelPilot.exe --apply "Night" : apply a profile without opening the app (for shortcuts and
        // scheduled tasks). Writes what the monitor reports afterwards to %TEMP%\PanelPilot-apply.txt.
        if (args.Length == 2 && args[0] == "--apply")
        {
            var p = Profiles.Load().FirstOrDefault(x => string.Equals(x.Name, args[1], StringComparison.OrdinalIgnoreCase));
            var log = new List<string>();
            if (p is null) log.Add($"No profile named {args[1]}");
            else
            {
                var (ok, tried) = Profiles.Apply(p);
                log.Add($"{p.Name}: {ok} of {tried} accepted");
                Thread.Sleep(500);
                foreach (var code in Profiles.ApplyOrder)
                {
                    string key = code.ToString("X2");
                    string want = p.Values.TryGetValue(key, out int w) ? w.ToString("X2") : "--";
                    log.Add($"{key} want {want} now {(Ddc.Get(code) is int v ? v.ToString("X2") : "?")}");
                }
            }
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "PanelPilot-apply.txt"), log);
            return;
        }
        if (args.Length == 2 && args[0] == "--snapmap")
        {
            ApplicationConfiguration.Initialize();
            var m = new MapperForm(); m.Snapshot(args[1]); Application.Run();
            return;
        }
        if (args.Length == 2 && args[0] == "--snapshot")
        {
            ApplicationConfiguration.Initialize();
            var f = new PanelForm(); f.Snapshot(args[1]); Application.Run();
            return;
        }
        // PanelPilot.exe --tick 30 : run the automatic engine for N seconds without the tray and log what it did
        // (idle time, full-screen state, notes) to %TEMP%\PanelPilot-auto.txt. For testing.
        if (args.Length == 2 && args[0] == "--tick" && int.TryParse(args[1], out int secs))
        {
            var eng = new AutoEngine(); var log = new List<string>();
            for (int i = 0; i < secs / 3; i++)
            {
                eng.LastNote = ""; eng.Tick();
                log.Add($"{DateTime.Now:HH:mm:ss} idle {Auto.IdleTime().TotalSeconds:0}s fullscreen {Auto.FullScreenBusy()} note '{eng.LastNote}'");
                Thread.Sleep(3000);
            }
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "PanelPilot-auto.txt"), log);
            return;
        }
        using var mutex = new Mutex(true, "PanelPilot.SingleInstance", out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
    }
}
