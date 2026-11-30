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
        using var mutex = new Mutex(true, "PanelPilot.SingleInstance", out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
    }
}
