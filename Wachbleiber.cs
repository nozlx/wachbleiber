// Wachbleiber – hält deinen PC wach, solange du willst. Ohne die Energieeinstellungen anzufassen.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [STAThread]
    static void Main()
    {
        UI.Init();
        string[] a = Environment.GetCommandLineArgs();
        int art = Array.IndexOf(a, "--tasse");
        if (art > 0) { Awake.SaveCup(a[art + 1]); return; }
        bool hidden = Array.IndexOf(a, "--versteckt") > 0;
        Application.Run(new Awake(hidden));
    }
}

class Awake : Form
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    const uint CONTINUOUS = 0x80000000, SYSTEM = 0x1, DISPLAY = 0x2;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static readonly string[] Labels = { "Immer", "30 Min.", "1 Std.", "2 Std.", "4 Std." };
    static readonly int[] Minutes = { 0, 30, 60, 120, 240 };

    readonly Btn[] durations = new Btn[5];
    readonly Toggle screen = new Toggle("Bildschirm darf ausgehen");
    readonly Toggle autostart = new Toggle("Mit Windows starten");
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Timer tick = new Timer { Interval = 50 };
    readonly Icon iconOn, iconOff;
    bool active, quitting, startHidden;
    int choice;
    DateTime until;
    Rectangle big;
    bool overBig;

    public Awake(bool hidden)
    {
        startHidden = hidden;
        Text = "Wachbleiber";
        Icon = UI.AppIcon();
        BackColor = UI.Bg;
        ClientSize = new Size(UI.P(440), UI.P(560));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true;

        big = new Rectangle(ClientSize.Width / 2 - UI.P(90), UI.P(92), UI.P(180), UI.P(180));
        for (int i = 0; i < 5; i++)
        {
            int idx = i;
            Btn b = new Btn(Labels[i]) { Font = UI.F(9.5f, true), Size = new Size(UI.P(76), UI.P(36)) };
            b.Location = new Point(UI.P(22) + i * UI.P(80), UI.P(352));
            b.Click += delegate { choice = idx; if (active) Start(); UpdateUi(); };
            durations[i] = b; Controls.Add(b);
        }
        screen.Size = autostart.Size = new Size(UI.P(396), UI.P(40));
        screen.Location = new Point(UI.P(22), UI.P(412));
        autostart.Location = new Point(UI.P(22), UI.P(456));
        autostart.On = IsAutostart();
        screen.Changed += delegate { if (active) Apply(); };
        autostart.Changed += delegate { SetAutostart(autostart.On); };
        Controls.Add(screen); Controls.Add(autostart);

        iconOn = MakeTrayIcon(true); iconOff = MakeTrayIcon(false);
        tray.Visible = !UI.Test;
        tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Flip(); };
        tray.DoubleClick += delegate { ShowWindow(); };
        ContextMenuStrip m = new ContextMenuStrip { Font = UI.F(10, false), ShowImageMargin = false };
        m.Items.Add("An / Aus", null, delegate { Flip(); });
        for (int i = 0; i < 5; i++) { int idx = i; m.Items.Add("Wach bleiben: " + Labels[i], null, delegate { choice = idx; Start(); }); }
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Fenster zeigen", null, delegate { ShowWindow(); });
        m.Items.Add("Beenden", null, delegate { quitting = true; Close(); });
        tray.ContextMenuStrip = m;

        tick.Tick += delegate { Tick(); };
        tick.Start();
        UpdateUi();
        // "Wachbleiber.exe --an" startet gleich eingeschaltet.
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--an") > 0) Start();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.Dark(this); }

    protected override void SetVisibleCore(bool value)
    {
        if (startHidden && !IsHandleCreated) { CreateHandle(); value = false; startHidden = false; }
        base.SetVisibleCore(value);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Hide();
        if (e.KeyCode == Keys.Space) Flip();
        base.OnKeyDown(e);
    }

    void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    void Flip() { if (active) Stop(); else Start(); }

    void Start()
    {
        active = true;
        until = Minutes[choice] == 0 ? DateTime.MaxValue : DateTime.Now.AddMinutes(Minutes[choice]);
        Apply();
        UpdateUi();
    }

    void Apply()
    {
        SetThreadExecutionState(CONTINUOUS | SYSTEM | (screen.On ? 0 : DISPLAY));
    }

    void Stop()
    {
        active = false;
        SetThreadExecutionState(CONTINUOUS);
        UpdateUi();
    }

    void Tick()
    {
        if (active && DateTime.Now >= until)
        {
            Stop();
            if (!UI.Test) tray.ShowBalloonTip(4000, "Wachbleiber", "Die Zeit ist um. Dein PC darf jetzt wieder schlafen.", ToolTipIcon.Info);
        }
        if (active)
        {
            string rem = Remaining();
            if (tray.Text != rem) tray.Text = rem;
            if (Visible) Invalidate(new Rectangle(0, UI.P(60), ClientSize.Width, UI.P(280)));
        }
    }

    string Remaining()
    {
        if (!active) return "Wachbleiber – aus";
        if (until == DateTime.MaxValue) return "Wachbleiber – wach, bis du es ausschaltest";
        TimeSpan t = until - DateTime.Now;
        return "Wachbleiber – noch " + (t.TotalHours >= 1 ? ((int)t.TotalHours + " Std. " + t.Minutes + " Min.") : (t.Minutes + " Min. " + t.Seconds + " Sek."));
    }

    void UpdateUi()
    {
        for (int i = 0; i < 5; i++) durations[i].Accent = i == choice ? Color.FromArgb(255, 170, 60) : Color.Empty;
        tray.Icon = active ? iconOn : iconOff;
        tray.Text = Remaining();
        Invalidate();
    }

    static bool IsAutostart()
    {
        try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Wachbleiber") != null; } catch { return false; }
    }

    static void SetAutostart(bool on)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (on) k.SetValue("Wachbleiber", "\"" + Application.ExecutablePath + "\" --versteckt");
                else k.DeleteValue("Wachbleiber", false);
            }
        }
        catch { }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool o = Inside(e.Location);
        if (o != overBig) { overBig = o; Cursor = o ? Cursors.Hand : Cursors.Default; Invalidate(big); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e) { if (Inside(e.Location)) Flip(); base.OnMouseClick(e); }

    bool Inside(Point p)
    {
        float dx = p.X - (big.X + big.Width / 2f), dy = p.Y - (big.Y + big.Height / 2f);
        return dx * dx + dy * dy <= big.Width * big.Width / 4f;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quitting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; Hide();
            if (!UI.Test) tray.ShowBalloonTip(3000, "Wachbleiber läuft weiter", "Klick auf das Symbol hier unten schaltet an und aus.", ToolTipIcon.Info);
            return;
        }
        SetThreadExecutionState(CONTINUOUS);
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    static void DrawCup(Graphics g, RectangleF r, Color c, bool steam, float t)
    {
        float u = r.Width / 100f;
        using (SolidBrush b = new SolidBrush(c))
        using (Pen p = new Pen(c, 7 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            using (GraphicsPath cup = new GraphicsPath())
            {
                cup.AddLine(r.X + 18 * u, r.Y + 42 * u, r.X + 70 * u, r.Y + 42 * u);
                cup.AddBezier(r.X + 70 * u, r.Y + 42 * u, r.X + 70 * u, r.Y + 76 * u, r.X + 62 * u, r.Y + 84 * u, r.X + 44 * u, r.Y + 84 * u);
                cup.AddBezier(r.X + 44 * u, r.Y + 84 * u, r.X + 26 * u, r.Y + 84 * u, r.X + 18 * u, r.Y + 76 * u, r.X + 18 * u, r.Y + 42 * u);
                g.FillPath(b, cup);
            }
            g.DrawArc(p, r.X + 62 * u, r.Y + 50 * u, 22 * u, 20 * u, -90, 180);
            g.DrawLine(p, r.X + 14 * u, r.Y + 92 * u, r.X + 74 * u, r.Y + 92 * u);
            if (steam)
                for (int i = 0; i < 3; i++)
                {
                    float x = r.X + (30 + i * 14) * u, off = (float)Math.Sin(t * 2 + i) * 3 * u;
                    using (Pen sp = new Pen(Color.FromArgb(160, c), 4.5f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawBezier(sp, x, r.Y + 34 * u, x + 6 * u + off, r.Y + 26 * u, x - 6 * u - off, r.Y + 18 * u, x + off, r.Y + 8 * u);
                }
        }
    }

    // Weiße Tasse als Vorlage für das App-Icon.
    public static void SaveCup(string path)
    {
        using (Bitmap b = new Bitmap(256, 256))
        {
            using (Graphics g = Graphics.FromImage(b)) { UI.Hq(g); DrawCup(g, new RectangleF(0, 0, 256, 256), Color.White, true, 0.6f); }
            b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static Icon MakeTrayIcon(bool on)
    {
        int s = UI.P(32);
        using (Bitmap b = new Bitmap(s, s))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                UI.Hq(g);
                DrawCup(g, new RectangleF(0, 0, s, s), on ? Color.FromArgb(255, 180, 70) : Color.FromArgb(170, 170, 190), on, 0);
            }
            return Icon.FromHandle(b.GetHicon());
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        int w = ClientSize.Width;
        using (LinearGradientBrush bg = new LinearGradientBrush(ClientRectangle, active ? Color.FromArgb(46, 34, 18) : Color.FromArgb(26, 26, 36), UI.Bg, 90f)) g.FillRectangle(bg, ClientRectangle);
        using (Font f = UI.F(18, true)) using (SolidBrush b = new SolidBrush(UI.Text)) g.DrawString("Wachbleiber", f, b, 20 * u, 16 * u);
        using (Font f = UI.F(10, false)) using (SolidBrush b = new SolidBrush(UI.Dim)) g.DrawString("Kein Bildschirmschoner, kein Ruhezustand.", f, b, 23 * u, 52 * u);

        // Großer runder Knopf
        RectangleF r = big;
        if (active)
            using (GraphicsPath gp = new GraphicsPath())
            {
                RectangleF halo = RectangleF.Inflate(r, 30 * u, 30 * u);
                gp.AddEllipse(halo);
                using (PathGradientBrush pg = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(90, 255, 170, 60), SurroundColors = new[] { Color.FromArgb(0, 255, 170, 60) } })
                    g.FillEllipse(pg, halo);
            }
        Color face = active ? Color.FromArgb(255, 170, 60) : UI.Card2;
        if (overBig) face = UI.Mix(face, Color.White, 0.1f);
        using (LinearGradientBrush lb = new LinearGradientBrush(r, UI.Mix(face, Color.White, 0.15f), face, 90f)) g.FillEllipse(lb, r);
        DrawCup(g, RectangleF.Inflate(r, -45 * u, -45 * u), active ? Color.FromArgb(60, 34, 10) : UI.Dim, active, Environment.TickCount / 1000f);

        string state = active ? "Dein PC bleibt wach" : "Aus – PC schläft wie gewohnt";
        using (Font f = UI.F(14, true)) UI.Centered(g, state, f, active ? Color.FromArgb(255, 200, 120) : UI.Text, new RectangleF(0, 284 * u, w, 30 * u));
        string sub = active ? Remaining().Replace("Wachbleiber – ", "") : "Klick auf die Tasse oder drück die Leertaste";
        using (Font f = UI.F(10, false)) UI.Centered(g, sub, f, UI.Dim, new RectangleF(0, 312 * u, w, 24 * u));

        using (Font f = UI.F(9, false))
            UI.Centered(g, "Schließen = läuft unten rechts bei der Uhr weiter", f, Color.FromArgb(110, 110, 130), new RectangleF(0, 516 * u, w, 24 * u));
    }
}
