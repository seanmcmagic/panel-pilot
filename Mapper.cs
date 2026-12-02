using System.Text.Json;
namespace PanelPilot;

// Map settings: watches the monitor's unnamed VCP codes while you change options in its own menu, and shows which
// code moved. READ ONLY: this window never writes to the monitor. Names you give are saved in
// %APPDATA%\PanelPilot\vcp-map.json.
sealed class MapperForm : Form
{
    // Unnamed vendor codes the PG42UQ answers (capabilities string, 2026-11-30), plus two known ones as a sanity check.
    static readonly byte[] Codes = { 0xE6, 0xE9, 0xEA, 0xEB, 0xF2, 0xF4, 0xF5, 0xF9, 0xFC, 0xDC, 0x10 };
    static readonly Color Bg = Color.FromArgb(24, 24, 27), Text1 = Color.FromArgb(236, 236, 240), Text2 = Color.FromArgb(150, 150, 160),
        Hit = Color.FromArgb(90, 170, 255);
    static string MapPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PanelPilot", "vcp-map.json");

    readonly Dictionary<byte, Label> cells = new();
    readonly Dictionary<byte, int?> last = new();
    readonly Label change = new() { AutoSize = true, Text = "Waiting for a change…" };
    readonly TextBox name = new() { Width = S(320) };
    readonly Button save = new() { Text = "Save name", AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Color.FromArgb(236, 236, 240), BackColor = Color.FromArgb(36, 36, 40) };
    readonly System.Windows.Forms.Timer poll = new() { Interval = 900 };
    static int S(int v) => PanelForm.S(v);
    (byte code, int from, int to)? pending;
    int busy;

    public MapperForm()
    {
        Text = "Panel Pilot: map settings"; BackColor = Bg; ForeColor = Text1; Font = new Font("Segoe UI", 10f);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; FormBorderStyle = FormBorderStyle.FixedToolWindow; StartPosition = FormStartPosition.CenterScreen;
        var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(S(16)), WrapContents = false };
        body.Controls.Add(new Label { AutoSize = true, ForeColor = Text2, MaximumSize = new Size(S(520), 0),
            Text = "Open the monitor's own menu and change ONE option. The code that moved lights up. Type what you changed and save it. Values are hex (37 = 55). This window only reads from the monitor." });
        var grid = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(S(560), 0), WrapContents = true, Margin = new Padding(0, S(12), 0, S(12)) };
        foreach (var c in Codes)
        {
            var l = new Label { AutoSize = false, Width = S(96), Height = S(30), TextAlign = ContentAlignment.MiddleCenter, Text = $"{c:X2}  ··", BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, S(6), S(6)), Font = new Font("Consolas", 10f) };
            cells[c] = l; grid.Controls.Add(l);
        }
        body.Controls.Add(grid);
        change.ForeColor = Hit; body.Controls.Add(change);
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, S(8), 0, 0) };
        name.BackColor = Color.FromArgb(36, 36, 40); name.ForeColor = Text1; name.PlaceholderText = "What did you change? (e.g. Shadow Boost: Level 1)";
        save.Click += (_, _) => Save();
        row.Controls.Add(name); row.Controls.Add(save);
        body.Controls.Add(row);
        Controls.Add(body);
        poll.Tick += (_, _) => Poll();
        Shown += (_, _) => { Poll(); poll.Start(); };
        FormClosed += (_, _) => poll.Stop();
    }

    // PanelPilot.exe --snapmap out.png : draw this window off screen after two readings, for layout checks.
    bool snap; protected override bool ShowWithoutActivation => snap;
    public void Snapshot(string path)
    {
        snap = true; StartPosition = FormStartPosition.Manual; Location = new Point(-30000, -30000); Opacity = 0.01; Show();
        var t = new System.Windows.Forms.Timer { Interval = 2500 };
        t.Tick += (_, _) => { t.Stop(); Opacity = 1; using var bmp = new Bitmap(Width, Height); DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height)); bmp.Save(path); Application.Exit(); };
        t.Start();
    }

    void Poll()
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) return;
        Task.Run(() =>
        {
            var now = Codes.ToDictionary(c => c, c => Ddc.Get(c));
            BeginInvoke(() =>
            {
                busy = 0;
                foreach (var (c, v) in now)
                {
                    cells[c].Text = $"{c:X2}  {(v is int x ? x.ToString("X2") : "--")}";
                    if (last.TryGetValue(c, out var was) && was is int a && v is int b && a != b)
                    {
                        foreach (var l in cells.Values) l.ForeColor = Text1;
                        cells[c].ForeColor = Hit;
                        pending = (c, a, b);
                        change.Text = $"{c:X2} changed {a:X2} → {b:X2}";
                        name.Focus();
                    }
                    last[c] = v;
                }
            });
        });
    }

    void Save()
    {
        if (pending is not { } p || name.Text.Trim() == "") return;
        var list = new List<Dictionary<string, string>>();
        try { if (File.Exists(MapPath)) list = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(File.ReadAllText(MapPath)) ?? new(); } catch { }
        list.Add(new() { ["code"] = p.code.ToString("X2"), ["from"] = p.from.ToString("X2"), ["to"] = p.to.ToString("X2"), ["what"] = name.Text.Trim(), ["when"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
        Directory.CreateDirectory(Path.GetDirectoryName(MapPath)!);
        File.WriteAllText(MapPath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        change.Text = $"Saved: {p.code:X2} = {name.Text.Trim()} ({list.Count} saved so far)";
        name.Text = ""; pending = null;
    }
}
