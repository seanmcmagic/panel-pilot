using System.Diagnostics;
using System.Drawing.Drawing2D;
namespace PanelPilot;

sealed class TrayContext : ApplicationContext
{
    readonly NotifyIcon tray;
    readonly PanelForm panel = new();
    readonly System.Windows.Forms.Timer autoTimer = new() { Interval = 3000 };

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
        tray.ContextMenuStrip.Items.Add("Map settings…", null, (_, _) => new MapperForm().Show());
        tray.ContextMenuStrip.Items.Add("Quit", null, (_, _) => { autoTimer.Stop(); PanelForm.Engine.RestoreNow(); tray.Visible = false; Application.Exit(); });
        autoTimer.Tick += (_, _) => Task.Run(PanelForm.Engine.Tick);
        autoTimer.Start();
        PanelForm.Engine.Changed += () => { var n = PanelForm.Engine.LastNote; panel.BeginInvoke(() => panel.ShowNote(n)); };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) panel.Toggle(); };
    }
}

sealed class PanelForm : Form
{
    static readonly Color Bg = Color.FromArgb(24, 24, 27), Card = Color.FromArgb(36, 36, 40),
        Line = Color.FromArgb(58, 58, 64), Text1 = Color.FromArgb(236, 236, 240), Text2 = Color.FromArgb(150, 150, 160),
        Accent = Color.FromArgb(220, 60, 70);

    public static readonly Settings Cfg = Settings.Load();
    public static readonly AutoEngine Engine = new();
    // Sizes below are written for 96 DPI. Fonts scale with the display setting by themselves, fixed pixel sizes don't,
    // so at 200% the text outgrew its boxes (2026-12-01, Sean's screenshot). S() scales a 96-DPI size to this screen.
    static readonly float K = GetScale();
    static float GetScale() { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; }
    public static int S(int px) => (int)Math.Round(px * K);
    static Padding P(int l, int t, int r, int b) => new(S(l), S(t), S(r), S(b));
    // VCP 0x60 input codes on the PG42UQ.
    public static readonly (int code, string port)[] Inputs = { (0x0F, "DisplayPort"), (0x11, "HDMI 1"), (0x12, "HDMI 2"), (0x53, "HDMI 3"), (0x54, "HDMI 4") };

    readonly FlowLayoutPanel root = new() { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = new Padding(0), BackColor = Bg };
    FlowLayoutPanel body = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = P(16, 16, 16, 16), BackColor = Bg };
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
        Controls.Add(root); root.Controls.Add(body);
        Deactivate += (_, _) => Hide();

        var title = new Label { Text = "PG42UQ", Font = new Font("Segoe UI Semibold", 13f), AutoSize = true, ForeColor = Text1 };
        body.Controls.Add(title);
        body.Controls.Add(status);

        body.Controls.Add(Section("Profiles"));
        profileGrid = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(S(340), 0), Margin = new Padding(0) };
        body.Controls.Add(profileGrid);
        BuildProfileButtons();

        body.Controls.Add(Section("Input"));
        var grid = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(S(340), 0), Margin = new Padding(0) };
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
        lockNote = new Label { AutoSize = true, ForeColor = Color.FromArgb(240, 190, 90), MaximumSize = new Size(S(330), 0), Font = new Font("Segoe UI", 8.5f), Visible = false };
        body.Controls.Add(lockNote);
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

        // Second column: automatic behaviour, OLED care, map settings, Deskflow.
        body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = P(8, 16, 16, 16), BackColor = Bg };
        root.Controls.Add(body);
        BuildMonitorSection();
        BuildAutoSection();
        BuildOledSection();
        body.Controls.Add(Section("Monitor menu"));
        var mapBtn = MakeButton("Map settings…", 160, 32);
        mapBtn.Click += (_, _) => new MapperForm().Show();
        body.Controls.Add(mapBtn);
        body.Controls.Add(new Label { Text = "Find out what the monitor's unnamed options do. Read only.", AutoSize = true, ForeColor = Text2, MaximumSize = new Size(S(330), 0), Font = new Font("Segoe UI", 8.5f) });

        if (!Cfg.DeskflowReady) return;   // the sharing section only appears when settings.json points at Deskflow
        body.Controls.Add(Section("Keyboard and mouse sharing (Deskflow)"));
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        deskflowLbl = new Label { AutoSize = true, ForeColor = Text2, Margin = P(0, 8, 12, 0) };
        deskflowBtn = MakeButton("", 110, 30);
        deskflowBtn.Click += (_, _) => ToggleDeskflow();
        row.Controls.Add(deskflowLbl); row.Controls.Add(deskflowBtn);
        body.Controls.Add(row);
        body.Controls.Add(new Label { Text = "Moving the mouse off the screen edge switches the monitor input.", AutoSize = true, ForeColor = Text2, MaximumSize = new Size(S(330), 0), Font = new Font("Segoe UI", 8.5f) });
    }

    CheckBox adaptiveSync, powerLight, powerSaving; Label monitorRead, lockNote;
    CheckBox appOn, dimOn; FlowLayoutPanel ruleList; ComboBox defaultProf, dimAfter, dimTo; Label cleanLbl, noteLbl; Button cleanBtn;
    static readonly int[] DimAfterVals = { 2, 5, 10, 15, 30 }, DimToVals = { 0, 10, 20, 30 };
    int? panelHours;

    void BuildMonitorSection()
    {
        body.Controls.Add(Section("Monitor"));
        CheckBox Switch(string text, byte code, uint on, uint off)
        {
            var cb = new CheckBox { Text = text, AutoSize = true, ForeColor = Text1 };
            cb.CheckedChanged += (_, _) =>
            {
                if (loading) return;
                uint v = cb.Checked ? on : off;
                Run(() => Ddc.Set(code, v), () => Task.Delay(2500).ContinueWith(_ => BeginInvoke(Refresh_)));   // readback lags ~2 s
            };
            body.Controls.Add(cb);
            return cb;
        }
        adaptiveSync = Switch("Adaptive-Sync (G-SYNC Compatible)", 0xE6, 1, 0);
        powerLight = Switch("Power light", 0xEA, 1, 0);
        powerSaving = Switch("Power Saving mode", 0xFC, 1, 0);
        monitorRead = new Label { AutoSize = true, ForeColor = Text2, MaximumSize = new Size(S(330), 0), Font = new Font("Segoe UI", 8.5f), Margin = P(0, 4, 0, 0) };
        body.Controls.Add(monitorRead);
    }

    void BuildAutoSection()
    {
        var st = Engine.State;
        body.Controls.Add(Section("Profile per app"));
        appOn = new CheckBox { Text = "Switch profile when these apps run", AutoSize = true, ForeColor = Text1, Checked = st.AppRulesOn };
        appOn.CheckedChanged += (_, _) => { st.AppRulesOn = appOn.Checked; st.Save(); };
        body.Controls.Add(appOn);
        ruleList = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = P(0, 4, 0, 0) };
        body.Controls.Add(ruleList);
        var add = MakeButton("+ Add app", 120, 30); add.ForeColor = Text2;
        add.Click += (_, _) => AddAppMenu().Show(add, new Point(0, add.Height));
        body.Controls.Add(add);
        var names = new[] { "(leave as is)" }.Concat(profiles.Select(p => p.Name)).ToArray();
        defaultProf = Combo("Otherwise", names, i => { st.DefaultProfile = i == 0 ? "" : names[i]; st.Save(); return true; }, quiet: true);
        defaultProf.SelectedIndex = Math.Max(0, Array.IndexOf(names, st.DefaultProfile == "" ? "(leave as is)" : st.DefaultProfile));
        BuildRules();
    }

    void BuildRules()
    {
        ruleList.SuspendLayout(); ruleList.Controls.Clear();
        var st = Engine.State;
        if (st.Rules.Count == 0) ruleList.Controls.Add(new Label { Text = "No apps yet.", AutoSize = true, ForeColor = Text2 });
        foreach (var r in st.Rules)
        {
            var rule = r;
            var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            row.Controls.Add(new Label { Text = $"{Auto.Label(rule)}  →  {rule.Profile}", AutoSize = true, MinimumSize = new Size(S(250), 0), ForeColor = Text1, Margin = P(0, 6, 0, 0) });
            var x = MakeButton("×", 30, 28); x.Margin = P(4, 0, 0, 4);
            x.Click += (_, _) => { st.Rules.Remove(rule); st.Save(); BuildRules(); };
            row.Controls.Add(x);
            ruleList.Controls.Add(row);
        }
        ruleList.ResumeLayout();
    }

    ContextMenuStrip AddAppMenu()
    {
        var m = new ContextMenuStrip();
        void Item(string label, string match)
        {
            var it = new ToolStripMenuItem(label);
            foreach (var p in Profiles.Load())
            {
                var prof = p.Name;
                it.DropDownItems.Add(prof, null, (_, _) =>
                {
                    var st = Engine.State;
                    st.Rules.RemoveAll(r => r.Match.Equals(match, StringComparison.OrdinalIgnoreCase));
                    st.Rules.Add(new AppRule { Match = match, Profile = prof }); st.Save(); BuildRules();
                });
            }
            m.Items.Add(it);
        }
        Item("Any Steam game", "steam");
        m.Items.Add(new ToolStripSeparator());
        var apps = Process.GetProcesses().Where(p => { try { return p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle != ""; } catch { return false; } })
            .Select(p => p.ProcessName).Where(n => !n.Equals("PanelPilot", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase);
        foreach (var n in apps) Item(n, n);
        return m;
    }

    void BuildOledSection()
    {
        var st = Engine.State;
        body.Controls.Add(Section("OLED care"));
        dimOn = new CheckBox { Text = "Dim when I'm away", AutoSize = true, ForeColor = Text1, Checked = st.DimOn };
        dimOn.CheckedChanged += (_, _) => { st.DimOn = dimOn.Checked; st.Save(); };
        body.Controls.Add(dimOn);
        dimAfter = Combo("After", DimAfterVals.Select(v => $"{v} min").ToArray(), i => { st.DimAfterMin = DimAfterVals[i]; st.Save(); return true; }, quiet: true);
        dimAfter.SelectedIndex = Math.Max(0, Array.IndexOf(DimAfterVals, st.DimAfterMin));
        dimTo = Combo("Dim to", DimToVals.Select(v => $"brightness {v}").ToArray(), i => { st.DimTo = DimToVals[i]; st.Save(); return true; }, quiet: true);
        dimTo.SelectedIndex = Math.Max(0, Array.IndexOf(DimToVals, st.DimTo));
        body.Controls.Add(new Label { Text = "Not while a profile-per-app app runs, a full-screen game or video is in front, or the monitor shows the Mac.", AutoSize = true, ForeColor = Text2, MaximumSize = new Size(S(330), 0), Font = new Font("Segoe UI", 8.5f) });
        var row = new FlowLayoutPanel { AutoSize = true, Margin = P(0, 10, 0, 0) };
        cleanLbl = new Label { AutoSize = true, ForeColor = Text1, MaximumSize = new Size(S(230), 0), Margin = P(0, 6, 8, 0), Text = "Pixel cleaning: reading…" };
        cleanBtn = MakeButton("I ran it", 90, 30);
        cleanBtn.Click += (_, _) => { if (panelHours is int h) { st.LastCleanHours = h; st.Save(); UpdateClean(); } };
        row.Controls.Add(cleanLbl); row.Controls.Add(cleanBtn);
        body.Controls.Add(row);
        noteLbl = new Label { AutoSize = true, ForeColor = Text2, MaximumSize = new Size(S(330), 0), Font = new Font("Segoe UI", 8.5f), Margin = P(0, 8, 0, 0) };
        body.Controls.Add(noteLbl);
    }

    void UpdateClean()
    {
        if (panelHours is not int h) return;
        var st = Engine.State;
        if (st.LastCleanHours is null) { st.LastCleanHours = h; st.Save(); }
        int since = h - st.LastCleanHours.Value;
        bool due = since >= st.CleanEvery;
        cleanLbl.Text = due ? $"Pixel cleaning due: {since:N0} h since you last ran it. Start it from the monitor's menu." : $"Pixel cleaning: {since:N0} h since last (reminds at {st.CleanEvery:N0} h)";
        cleanLbl.ForeColor = due ? Color.FromArgb(240, 190, 90) : Text1;
    }

    public void ShowNote(string note) { if (noteLbl is not null) noteLbl.Text = note; }

    // PanelPilot.exe --snapshot out.png : draw the panel off screen (with live monitor values) and save it as an image.
    // Lets a layout change be checked without putting a window in front of anyone.
    bool snap;
    protected override bool ShowWithoutActivation => snap;   // a snapshot never takes focus
    public void Snapshot(string path)
    {
        snap = true; Location = new Point(-30000, -30000); Opacity = 0.01; Show(); Refresh_();
        var t = new System.Windows.Forms.Timer { Interval = 3000 };
        t.Tick += (_, _) =>
        {
            t.Stop(); Opacity = 1; if (!Visible) Show(); PerformLayout();
            using var bmp = new Bitmap(Width, Height); DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            Application.Exit();
        };
        t.Start();
    }

    public void Toggle()
    {
        if (Visible) { Hide(); return; }
        var wa = Screen.PrimaryScreen.WorkingArea;
        Show(); Location = new Point(wa.Right - Width - S(12), wa.Bottom - Height - S(12)); Activate();
        Refresh_();
    }

    void Refresh_()
    {
        status.Text = "Reading monitor…";
        UpdateDeskflow();
        Task.Run(() =>
        {
            var v = new Dictionary<byte, int?>();
            foreach (byte c in new byte[] { 0x60, 0xDC, 0x10, 0x12, 0x14, 0x72, 0x8A, 0x16, 0x18, 0x1A, 0x62, 0x8D, 0xEC, 0xF6, 0xEE, 0xAE, 0xC0, 0xE6, 0xEA, 0xFC, 0xEF, 0xF0 }) v[c] = Ddc.Get(c);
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
                if (v[0xC0] is int hrs) { extra += $" · panel {hrs:N0} h"; panelHours = hrs; UpdateClean(); }
                if (v[0x8D] is int m) mute.Checked = m == 1;
                if (v[0xEC] is int ch) crosshair.SelectedIndex = ch >= 6 && ch <= 0x0B ? ch - 5 : 0;
                if (v[0xF6] is int f && f <= 2) fps.SelectedIndex = f;
                if (v[0xEE] is int t) timer.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { 0x00, 0x1E, 0x28, 0x32, 0x3C, 0x5A }, t));
                if (v[0xE6] is int as_) adaptiveSync.Checked = as_ == 1;
                if (v[0xEA] is int pl) powerLight.Checked = pl == 1;
                if (v[0xFC] is int ps) powerSaving.Checked = ps == 1;
                string sb = v[0xEF] switch { 0 => "Off", 1 => "Level 1", 2 => "Level 2", 3 => "Level 3", 0xFF => "Dynamic", null => "?", _ => "?" };
                string bl = v[0xF0] switch { 0 => "Off", int n => $"Level {n}", null => "?" };
                monitorRead.Text = $"Shadow Boost: {sb} · Blue Light Filter: {bl}. Change these two in the monitor's menu.";
                var locks = new List<string>();
                if (v[0xFC] == 1) locks.Add("Power Saving mode locks brightness, picture mode and 138 Hz");
                else if (v[0x10] == 0) locks.Add("Brightness reads 0: Uniform Brightness is probably on, which locks it");
                if (v[0xF0] is int f0 && f0 > 0) locks.Add("Blue Light Filter is on, so the monitor keeps Racing mode");
                lockNote.Text = string.Join(". ", locks) + (locks.Count > 0 ? "." : "");
                lockNote.Visible = locks.Count > 0;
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
                Engine.NoteManual(prof.Name);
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

    Label Section(string text) => new() { Text = text, AutoSize = true, ForeColor = Text2, Margin = P(0, 14, 0, 6) };

    Button MakeButton(string text, int w, int h)
    {
        var b = new Button { Text = text, Width = S(w), Height = S(h), FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Text1, Margin = P(0, 0, 8, 8) };
        b.FlatAppearance.BorderColor = Line;
        return b;
    }

    (TrackBar, Label) Slider(string name, byte code)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        var lbl = new Label { Text = name, AutoSize = true, MinimumSize = new Size(S(84), 0), ForeColor = Text1, Margin = P(0, 4, 0, 0) };
        var tb = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false, Width = S(200), Height = S(28), BackColor = Bg };
        var val = new Label { AutoSize = true, MinimumSize = new Size(S(36), 0), ForeColor = Text1, Margin = P(4, 4, 0, 0), TextAlign = ContentAlignment.TopRight };
        var debounce = new System.Windows.Forms.Timer { Interval = 150 };
        debounce.Tick += (_, _) => { debounce.Stop(); uint v = (uint)tb.Value; Run(() => Ddc.Set(code, v)); };
        tb.ValueChanged += (_, _) => { val.Text = tb.Value.ToString(); if (!loading) { debounce.Stop(); debounce.Start(); } };
        row.Controls.Add(lbl); row.Controls.Add(tb); row.Controls.Add(val);
        body.Controls.Add(row);
        return (tb, val);
    }

    ComboBox Combo(string name, string[] items, Func<int, bool> apply, bool quiet = false)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Margin = P(0, 0, 0, 4) };
        var lbl = new Label { Text = name, AutoSize = true, MinimumSize = new Size(S(100), 0), ForeColor = Text1, Margin = P(0, 6, 0, 0) };
        var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(140), BackColor = Card, ForeColor = Text1, FlatStyle = FlatStyle.Flat };
        cb.HandleCreated += (_, _) => SetWindowTheme(cb.Handle, "DarkMode_CFD", null);   // dark box on Windows 11
        cb.Items.AddRange(items); cb.SelectedIndex = 0;
        cb.SelectedIndexChanged += (_, _) => { if (loading || cb.SelectedIndex < 0) return; int i = cb.SelectedIndex; if (quiet) apply(i); else Run(() => apply(i)); };
        row.Controls.Add(lbl); row.Controls.Add(cb);
        body.Controls.Add(row);
        return cb;
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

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
