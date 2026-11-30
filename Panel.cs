using System.Diagnostics;
using System.Drawing.Drawing2D;
namespace PanelPilot;

sealed class TrayContext : ApplicationContext
{
    readonly NotifyIcon tray;
    readonly PanelForm panel = new();

    public TrayContext()
    {
        tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) ?? SystemIcons.Application,
            Text = "Panel Pilot",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };
        foreach (var (code, port) in PanelForm.Inputs)
        {
            int c = code;
            tray.ContextMenuStrip.Items.Add("Switch to " + PanelForm.Cfg.NameFor(c, port), null, (_, _) => Ddc.Set(0x60, (uint)c));
        }
        var profMenu = new ToolStripMenuItem("Profiles");
        profMenu.DropDownItems.Add("(none)");
        profMenu.DropDownOpening += (_, _) =>
        {
            profMenu.DropDownItems.Clear();
            foreach (var p in Profiles.Load()) { var prof = p; profMenu.DropDownItems.Add(p.Name, null, (_, _) => Task.Run(() => Profiles.Apply(prof))); }
        };
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add(profMenu);
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add("Quit", null, (_, _) => { tray.Visible = false; Application.Exit(); });
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) panel.Toggle(); };
    }
}

sealed class PanelForm : Form
{
    static readonly Color Bg = Color.FromArgb(24, 24, 27), Card = Color.FromArgb(36, 36, 40),
        Line = Color.FromArgb(58, 58, 64), Text1 = Color.FromArgb(236, 236, 240), Text2 = Color.FromArgb(150, 150, 160),
        Accent = Color.FromArgb(220, 60, 70);

    public static readonly Settings Cfg = Settings.Load();
    // VCP 0x60 input codes on the PG42UQ.
    public static readonly (int code, string port)[] Inputs = { (0x0F, "DisplayPort"), (0x11, "HDMI 1"), (0x12, "HDMI 2"), (0x53, "HDMI 3"), (0x54, "HDMI 4") };

    readonly FlowLayoutPanel body = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(16), BackColor = Bg };
    readonly Dictionary<int, Button> inputButtons = new();
    readonly Label status = new() { AutoSize = true, ForeColor = Text2, Font = new Font("Segoe UI", 8.5f) };
    TrackBar bright, contrast, volume;
    Label brightVal, contrastVal, volumeVal;
    ComboBox crosshair, fps, timer, pictureMode;
    // GameVisual modes (VCP DC), read from the PG42UQ's own menu on 2026-11-30. Reads 0x20 in PIP/PBP.
    static readonly string[] ModeNames = { "Scenery", "Racing", "Cinema", "RTS/RPG", "FPS", "sRGB", "MOBA", "User" };
    static readonly int[] ModeCodes = { 0x0B, 0x11, 0x03, 0x12, 0x13, 0x0D, 0x14, 0x0E };
    CheckBox mute;
    Label pictureModeNote;
    ComboBox colorTemp, gamma;
    TrackBar saturation, redGain, greenGain, blueGain;
    Label saturationVal, redVal, greenVal, blueVal;
    FlowLayoutPanel profileGrid;
    List<Profile> profiles = Profiles.Load();
    // VCP 14 (MCCS colour preset) and 72 (gamma, value = gamma x 100 - 100), as listed by the monitor.
    static readonly string[] TempNames = { "4000K", "5000K", "6500K", "7500K", "8200K", "9300K", "10000K", "User" };
    static readonly int[] TempCodes = { 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0B };
    static readonly string[] GammaNames = { "1.8", "2.0", "2.2", "2.4", "2.6" };
    static readonly int[] GammaCodes = { 0x50, 0x64, 0x78, 0x8C, 0xA0 };
    Button deskflowBtn; Label deskflowLbl;
    bool loading;

    public PanelForm()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        BackColor = Bg; ForeColor = Text1; Font = new Font("Segoe UI", 9.5f);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; StartPosition = FormStartPosition.Manual;
        Controls.Add(body);
        Deactivate += (_, _) => Hide();

        var title = new Label { Text = "PG42UQ", Font = new Font("Segoe UI Semibold", 13f), AutoSize = true, ForeColor = Text1 };
        body.Controls.Add(title);
        body.Controls.Add(status);

        body.Controls.Add(Section("Profiles"));
        profileGrid = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(340, 0), Margin = new Padding(0) };
        body.Controls.Add(profileGrid);
        BuildProfileButtons();

        body.Controls.Add(Section("Input"));
        var grid = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(340, 0), Margin = new Padding(0) };
        foreach (var (code, port) in Inputs)
        {
            string name = Cfg.NameFor(code, port);
            var b = MakeButton(name == port ? port : $"{name}\n{port}", 104, 46);
            int c = code;
            b.Click += (_, _) => Run(() => Ddc.Set(0x60, (uint)c), () => MarkInput(c));
            inputButtons[c] = b; grid.Controls.Add(b);
        }
        body.Controls.Add(grid);

        body.Controls.Add(Section("Picture"));
        pictureMode = Combo("Picture mode", ModeNames, i =>
        {
            bool ok = Ddc.Set(0xDC, (uint)ModeCodes[i]);
            if (ok) { Thread.Sleep(400); BeginInvoke(Refresh_); }
            return ok;
        });
        pictureModeNote = new Label { Text = "Picture modes are locked while PIP/PBP is on.", AutoSize = true, ForeColor = Text2, Font = new Font("Segoe UI", 8.5f), Visible = false };
        body.Controls.Add(pictureModeNote);
        (bright, brightVal) = Slider("Brightness", 0x10);
        (contrast, contrastVal) = Slider("Contrast", 0x12);
        colorTemp = Combo("Color temp", TempNames, i => SetAndRefresh(0x14, TempCodes[i]));
        gamma = Combo("Gamma", GammaNames, i => SetAndRefresh(0x72, GammaCodes[i]));
        (saturation, saturationVal) = Slider("Saturation", 0x8A);
        (redGain, redVal) = Slider("Red", 0x16);
        (greenGain, greenVal) = Slider("Green", 0x18);
        (blueGain, blueVal) = Slider("Blue", 0x1A);
        body.Controls.Add(new Label { Text = "Red, green and blue switch Color temp to User.", AutoSize = true, ForeColor = Text2, Font = new Font("Segoe UI", 8.5f) });

        body.Controls.Add(Section("Sound"));
        (volume, volumeVal) = Slider("Volume", 0x62);
        mute = new CheckBox { Text = "Mute", AutoSize = true, ForeColor = Text1 };
        mute.CheckedChanged += (_, _) => { if (!loading) Run(() => Ddc.Set(0x8D, mute.Checked ? 1u : 2u)); };
        body.Controls.Add(mute);

        body.Controls.Add(Section("GamePlus"));
        crosshair = Combo("Crosshair", new[] { "Off", "Style 1", "Style 2", "Style 3", "Style 4", "Style 5", "Style 6" },
            i => Ddc.Set(0xEC, i == 0 ? 0u : (uint)(0x05 + i)));
        fps = Combo("FPS counter", new[] { "Off", "Style 1", "Style 2" }, i => Ddc.Set(0xF6, (uint)i));
        var timerVals = new uint[] { 0x00, 0x1E, 0x28, 0x32, 0x3C, 0x5A };
        timer = Combo("Timer", new[] { "Off", "30 min", "40 min", "50 min", "60 min", "90 min" }, i => Ddc.Set(0xEE, timerVals[i]));

        if (!Cfg.DeskflowReady) return;   // the sharing section only appears when settings.json points at Deskflow
        body.Controls.Add(Section("Keyboard and mouse sharing (Deskflow)"));
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        deskflowLbl = new Label { AutoSize = true, ForeColor = Text2, Margin = new Padding(0, 8, 12, 0) };
        deskflowBtn = MakeButton("", 110, 30);
        deskflowBtn.Click += (_, _) => ToggleDeskflow();
        row.Controls.Add(deskflowLbl); row.Controls.Add(deskflowBtn);
        body.Controls.Add(row);
        body.Controls.Add(new Label { Text = "Moving the mouse off the screen edge switches the monitor input.", AutoSize = true, ForeColor = Text2, MaximumSize = new Size(330, 0), Font = new Font("Segoe UI", 8.5f) });
    }

    public void Toggle()
    {
        if (Visible) { Hide(); return; }
        var wa = Screen.PrimaryScreen.WorkingArea;
        Show(); Location = new Point(wa.Right - Width - 12, wa.Bottom - Height - 12); Activate();
        Refresh_();
    }

    void Refresh_()
    {
        status.Text = "Reading monitor…";
        UpdateDeskflow();
        Task.Run(() =>
        {
            var v = new Dictionary<byte, int?>();
            foreach (byte c in new byte[] { 0x60, 0xDC, 0x10, 0x12, 0x14, 0x72, 0x8A, 0x16, 0x18, 0x1A, 0x62, 0x8D, 0xEC, 0xF6, 0xEE, 0xAE, 0xC0 }) v[c] = Ddc.Get(c);
            BeginInvoke(() =>
            {
                loading = true;
                if (v[0x60] is int inp) MarkInput(inp);
                int mi = v[0xDC] is int dc ? Array.IndexOf(ModeCodes, dc) : -1;
                pictureMode.Enabled = mi >= 0;
                pictureMode.SelectedIndex = mi;
                pictureModeNote.Visible = v[0xDC] == 0x20;
                SetSlider(bright, brightVal, v[0x10]); SetSlider(contrast, contrastVal, v[0x12]); SetSlider(volume, volumeVal, v[0x62]);
                SetSlider(saturation, saturationVal, v[0x8A]);
                SetSlider(redGain, redVal, v[0x16]); SetSlider(greenGain, greenVal, v[0x18]); SetSlider(blueGain, blueVal, v[0x1A]);
                colorTemp.SelectedIndex = v[0x14] is int ct ? Array.IndexOf(TempCodes, ct) : -1;
                gamma.SelectedIndex = v[0x72] is int g ? Array.IndexOf(GammaCodes, g) : -1;
                string extra = "";
                if (v[0xAE] is int hz && hz > 0) extra += $" · {hz / 100.0:0} Hz";
                if (v[0xC0] is int hrs) extra += $" · panel {hrs:N0} h";
                if (v[0x8D] is int m) mute.Checked = m == 1;
                if (v[0xEC] is int ch) crosshair.SelectedIndex = ch >= 6 && ch <= 0x0B ? ch - 5 : 0;
                if (v[0xF6] is int f && f <= 2) fps.SelectedIndex = f;
                if (v[0xEE] is int t) timer.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { 0x00, 0x1E, 0x28, 0x32, 0x3C, 0x5A }, t));
                loading = false;
                status.Text = v[0x60] is null ? "Monitor not answering" : "Connected" + extra;
            });
        });
    }

    bool SetAndRefresh(byte code, int value)
    {
        bool ok = Ddc.Set(code, (uint)value);
        if (ok) { Thread.Sleep(300); BeginInvoke(Refresh_); }
        return ok;
    }

    void BuildProfileButtons()
    {
        profileGrid.SuspendLayout();
        profileGrid.Controls.Clear();
        foreach (var p in profiles)
        {
            var prof = p;
            var b = MakeButton(p.Name, 104, 32);
            b.Click += (_, _) =>
            {
                status.Text = $"Applying {prof.Name}…";
                Task.Run(() =>
                {
                    var (ok, tried) = Profiles.Apply(prof);
                    BeginInvoke(() => { Refresh_(); if (ok < tried) status.Text = $"{prof.Name}: {ok} of {tried} settings applied (this mode locks the rest)"; });
                });
            };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Update to current settings", null, (_, _) => Task.Run(() =>
            {
                var cur = Profiles.Capture(prof.Name);
                BeginInvoke(() => { prof.Values = cur.Values; Profiles.Save(profiles); status.Text = $"{prof.Name} updated"; });
            }));
            menu.Items.Add("Delete", null, (_, _) => { profiles.Remove(prof); Profiles.Save(profiles); BuildProfileButtons(); });
            b.ContextMenuStrip = menu;
            profileGrid.Controls.Add(b);
        }
        var add = MakeButton("+ Save current", 104, 32);
        add.ForeColor = Text2;
        add.Click += (_, _) =>
        {
            string name = $"Profile {profiles.Count + 1}";
            Task.Run(() =>
            {
                var cur = Profiles.Capture(name);
                BeginInvoke(() => { profiles.Add(cur); Profiles.Save(profiles); BuildProfileButtons(); status.Text = $"Saved as {name} (right-click a profile to update or delete it)"; });
            });
        };
        profileGrid.Controls.Add(add);
        profileGrid.ResumeLayout();
    }

    void MarkInput(int code)
    {
        foreach (var (c, b) in inputButtons) { b.FlatAppearance.BorderColor = c == code ? Accent : Line; b.FlatAppearance.BorderSize = c == code ? 2 : 1; }
    }

    static void SetSlider(TrackBar t, Label l, int? v) { if (v is int x && x >= 0 && x <= 100) { t.Value = x; l.Text = x.ToString(); } }

    void Run(Func<bool> action, Action after = null)
    {
        Task.Run(() =>
        {
            bool ok = action();
            BeginInvoke(() => { status.Text = ok ? "Connected" : "The monitor didn't accept that"; if (ok) after?.Invoke(); });
        });
    }

    Label Section(string text) => new() { Text = text, AutoSize = true, ForeColor = Text2, Margin = new Padding(0, 14, 0, 6) };

    Button MakeButton(string text, int w, int h)
    {
        var b = new Button { Text = text, Width = w, Height = h, FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Text1, Margin = new Padding(0, 0, 8, 8) };
        b.FlatAppearance.BorderColor = Line;
        return b;
    }

    (TrackBar, Label) Slider(string name, byte code)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        var lbl = new Label { Text = name, Width = 80, ForeColor = Text1, Margin = new Padding(0, 8, 0, 0) };
        var tb = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, Width = 200, BackColor = Bg };
        var val = new Label { Width = 36, ForeColor = Text1, Margin = new Padding(4, 8, 0, 0), TextAlign = ContentAlignment.TopRight };
        var debounce = new System.Windows.Forms.Timer { Interval = 150 };
        debounce.Tick += (_, _) => { debounce.Stop(); uint v = (uint)tb.Value; Run(() => Ddc.Set(code, v)); };
        tb.ValueChanged += (_, _) => { val.Text = tb.Value.ToString(); if (!loading) { debounce.Stop(); debounce.Start(); } };
        row.Controls.Add(lbl); row.Controls.Add(tb); row.Controls.Add(val);
        body.Controls.Add(row);
        return (tb, val);
    }

    ComboBox Combo(string name, string[] items, Func<int, bool> apply)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        var lbl = new Label { Text = name, Width = 100, ForeColor = Text1, Margin = new Padding(0, 6, 0, 0) };
        var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, BackColor = Card, ForeColor = Text1, FlatStyle = FlatStyle.Flat };
        cb.Items.AddRange(items); cb.SelectedIndex = 0;
        cb.SelectedIndexChanged += (_, _) => { if (!loading) { int i = cb.SelectedIndex; Run(() => apply(i)); } };
        row.Controls.Add(lbl); row.Controls.Add(cb);
        body.Controls.Add(row);
        return cb;
    }

    static bool DeskflowRunning() => Process.GetProcessesByName("deskflow-core").Length > 0;

    void UpdateDeskflow()
    {
        if (deskflowLbl is null) return;
        bool on = DeskflowRunning();
        deskflowLbl.Text = on ? "Deskflow is on" : "Deskflow is off";
        deskflowLbl.ForeColor = on ? Color.FromArgb(110, 200, 120) : Text2;
        deskflowBtn.Text = on ? "Turn off" : "Turn on";
    }

    void ToggleDeskflow()
    {
        try
        {
            if (DeskflowRunning()) foreach (var p in Process.GetProcessesByName("deskflow-core")) p.Kill();
            else Process.Start(new ProcessStartInfo(Cfg.DeskflowExe, $"server -s \"{Cfg.DeskflowConfig}\"") { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception ex) { status.Text = "Deskflow: " + ex.Message; }
        Task.Delay(800).ContinueWith(_ => BeginInvoke(UpdateDeskflow));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Line); e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
