using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
    private const string AppName = "HardwareFloat";
    internal const string ElevationArgument = "--resume-after-elevation";
    internal static readonly uint RestoreMessage = RegisterWindowMessage("HardwareFloat.Restore.CF921D45");

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--check")
        {
            using (var sampler = new HardwareSampler())
            {
                sampler.Read();
                Thread.Sleep(1100);
                Snapshot s = sampler.Read();
                File.WriteAllLines(args[1], new[] {
                    "Administrator=" + HardwareSampler.IsAdministrator(),
                    "CPU usage %=" + Number(s.CpuLoad), "CPU highest core °C=" + Number(s.CpuCoreMax),
                    "CPU package °C=" + Number(s.CpuPackage), "RAM usage %=" + Number(s.RamLoad),
                    "GPU=" + (s.GpuName ?? "unavailable"), "GPU core °C=" + Number(s.GpuCore),
                    "VRAM usage %=" + Number(s.VramLoad), "VRAM used GiB=" + Number(s.VramUsed),
                    "VRAM total GiB=" + Number(s.VramTotal), "VRAM °C=" + Number(s.VramTemperature),
                    "Sensor error=" + (s.SensorError ?? "none"), s.CoreDetails ?? ""
                });
                return s.CpuLoad.HasValue && s.RamLoad.HasValue ? 0 : 1;
            }
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string userId;
        using (var identity = WindowsIdentity.GetCurrent())
            userId = identity.User.Value;

        using (var instance = new Mutex(false, @"Local\HardwareFloat.CF921D45." + userId))
        {
            bool acquired;
            try
            {
                acquired = instance.WaitOne(Array.IndexOf(args, ElevationArgument) >= 0 ? 12000 : 0);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                IntPtr existing = FindWindow(null, AppName);
                if (existing != IntPtr.Zero)
                    PostMessage(existing, RestoreMessage, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }

            try
            {
                using (var window = new MonitorWindow())
                    Application.Run(window);
            }
            finally { instance.ReleaseMutex(); }
        }
        return 0;
    }

    private static string Number(double? value)
    {
        return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "unavailable";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string windowName);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}

internal sealed class MonitorWindow : Form
{
    private static readonly Color Background = Color.FromArgb(14, 20, 28);
    private static readonly Color Surface = Color.FromArgb(25, 34, 47);
    private static readonly Color Track = Color.FromArgb(49, 64, 82);
    private static readonly Color Ink = Color.FromArgb(241, 246, 252);
    private static readonly Color Muted = Color.FromArgb(176, 192, 211);
    private static readonly Color Blue = Color.FromArgb(117, 190, 255);
    private static readonly Color Green = Color.FromArgb(105, 221, 175);
    private static readonly Color Lavender = Color.FromArgb(191, 165, 255);
    private static readonly FontFamily BodyFont = InstalledFont("Microsoft YaHei UI Light", "Microsoft YaHei Light", "Microsoft YaHei UI");
    private static readonly FontFamily HeadingFont = InstalledFont("Arial Rounded MT Bold", "Segoe UI Semibold", "Segoe UI");

    private readonly HardwareSampler sampler = new HardwareSampler();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 2000 };
    private readonly ToolTip help = new ToolTip { AutoPopDelay = 20000, InitialDelay = 550 };
    private readonly bool administrator = HardwareSampler.IsAdministrator();
    private readonly Label cpuUsage, cpuTemperature, gpuName, vramUsage, gpuTemperature, vramTemperature, ramUsage, ramSize;
    private readonly Panel cpuCard, gpuCard, ramCard;
    private readonly Panel cpuBody, gpuBody, ramBody;
    private readonly LinkLabel elevate;
    private readonly Meter cpuMeter, vramMeter, ramMeter;
    private readonly NotifyIcon trayIcon;
    private readonly Icon trayImage;
    private readonly ContextMenuStrip trayMenu;
    private int cpuHeight, gpuHeight, ramHeight, cardGap, windowMargin, minimumWidth, restoreHeight;
    private bool layoutReady, hasGpu = true;
    private Task<Snapshot> pendingSample;

    public MonitorWindow()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(348, 319);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Text = "HardwareFloat";
        Font = new Font(BodyFont, 9);
        BackColor = Background;
        ForeColor = Ink;
        TopMost = true;
        Opacity = 0.88;
        KeyPreview = true;

        Label title = AddLabel(this, "HardwareFloat", 14, 6, 224, 33, 13, Ink, heading: true);
        title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        title.AutoEllipsis = true;
        title.MouseDown += DragWindow;
        MouseDown += DragWindow;

        AddTitleButton(242, TitleAction.Tray, "最小化到托盘", MoveToTray);
        AddTitleButton(273, TitleAction.Minimize, "最小化", delegate { WindowState = FormWindowState.Minimized; });
        AddTitleButton(304, TitleAction.Close, "关闭浮窗（Esc）", Close);
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

        cpuCard = AddCard(45, 69, out cpuBody);
        Panel cpu = cpuBody;
        AddLabel(cpu, "CPU 使用率", 12, 5, 130, 23, 10, Blue);
        cpuUsage = AddLabel(cpu, "—", 12, 26, 90, 28, 16, Ink, bold: true);
        cpuTemperature = AddLabel(cpu, "核心最高  —", 112, 26, 195, 28, 10, Muted, right: true);
        elevate = new LinkLabel { Text = "管理员授权测温", Bounds = cpuTemperature.Bounds, TextAlign = ContentAlignment.MiddleRight,
            LinkColor = Blue, ActiveLinkColor = Ink, Font = cpuTemperature.Font, Visible = false, TabStop = true,
            Anchor = cpuTemperature.Anchor };
        elevate.LinkClicked += RestartAsAdministrator;
        cpu.Controls.Add(elevate);
        elevate.BringToFront();
        cpuMeter = AddMeter(cpu, 57, Blue);

        gpuCard = AddCard(122, 112, out gpuBody);
        Panel gpu = gpuBody;
        AddLabel(gpu, "显存使用率", 12, 5, 132, 23, 10, Green);
        gpuName = AddLabel(gpu, "正在读取显卡", 12, 27, 296, 20, 9, Muted);
        gpuName.AutoEllipsis = true;
        gpuName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        vramUsage = AddLabel(gpu, "—", 12, 46, 85, 28, 16, Ink, bold: true);
        gpuTemperature = AddLabel(gpu, "—", 99, 46, 208, 28, 10, Muted, right: true);
        vramMeter = AddMeter(gpu, 76, Green);
        vramTemperature = AddLabel(gpu, "显存温度  —", 12, 83, 296, 23, 9, Muted);
        vramTemperature.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        vramTemperature.AutoEllipsis = true;

        ramCard = AddCard(242, 63, out ramBody);
        Panel ram = ramBody;
        AddLabel(ram, "内存使用率", 12, 4, 132, 21, 10, Lavender);
        ramUsage = AddLabel(ram, "—", 12, 23, 92, 27, 16, Ink, bold: true);
        ramSize = AddLabel(ram, "—", 111, 23, 196, 27, 10, Muted, right: true);
        ramMeter = AddMeter(ram, 52, Lavender);

        trayMenu = new ContextMenuStrip { Font = Font };
        trayMenu.Items.Add("显示浮窗", null, delegate { RestoreWindow(); });
        trayMenu.Items.Add("退出", null, delegate { Close(); });
        using (Stream iconStream = typeof(MonitorWindow).Assembly.GetManifestResourceStream("HardwareFloat.Tray.ico"))
            trayImage = new Icon(iconStream, SystemInformation.SmallIconSize);
        trayIcon = new NotifyIcon { Text = "HardwareFloat", Icon = trayImage, ContextMenuStrip = trayMenu };
        trayIcon.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) RestoreWindow(); };

        ResumeLayout(false);
        timer.Tick += RefreshReadings;
        Shown += RefreshReadings;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Rectangle desktop = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(Math.Max(desktop.Left, desktop.Right - Width - 22), desktop.Top + 22);
        cpuHeight = cpuCard.Height;
        gpuHeight = gpuCard.Height;
        ramHeight = ramCard.Height;
        cardGap = gpuCard.Top - cpuCard.Bottom;
        windowMargin = cpuCard.Left;
        minimumWidth = Width - (int)Math.Round(22 * DeviceDpi / 96.0);
        layoutReady = true;
        MinimumSize = new Size(minimumWidth, MinimumHeight());
        FitCards();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (HardwareSampler.IsAdministrator())
            ChangeWindowMessageFilterEx(Handle, Program.RestoreMessage, 1, IntPtr.Zero);
    }

    protected override void WndProc(ref Message message)
    {
        const int wmNcHitTest = 0x84;
        if (Program.RestoreMessage != 0 && message.Msg == Program.RestoreMessage)
        {
            RestoreWindow();
            return;
        }

        base.WndProc(ref message);
        if (message.Msg == wmNcHitTest && message.Result == new IntPtr(1))
        {
            long position = message.LParam.ToInt64();
            Point cursor = PointToClient(new Point((short)position, (short)(position >> 16)));
            int edge = Math.Max(5, 7 * DeviceDpi / 96);
            bool left = cursor.X < edge, right = cursor.X >= ClientSize.Width - edge;
            bool top = cursor.Y < edge, bottom = cursor.Y >= ClientSize.Height - edge;
            if (top) message.Result = new IntPtr(left ? 13 : right ? 14 : 12);
            else if (bottom) message.Result = new IntPtr(left ? 16 : right ? 17 : 15);
            else if (left || right) message.Result = new IntPtr(left ? 10 : 11);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (layoutReady && WindowState == FormWindowState.Normal)
        {
            if (restoreHeight > 0)
            {
                int height = restoreHeight;
                restoreHeight = 0;
                ClientSize = new Size(ClientSize.Width, height);
            }
            FitCards();
        }
    }

    private int MinimumHeight()
    {
        return cpuCard.Top + cpuHeight + ramHeight + cardGap + windowMargin + (hasGpu ? gpuHeight + cardGap : 0);
    }

    private void FitCards()
    {
        int extra = Math.Max(0, ClientSize.Height - MinimumHeight());
        int perCard = extra / (hasGpu ? 3 : 2);
        cpuCard.Height = cpuHeight + perCard;
        cpuBody.Top = perCard / 2;
        gpuCard.Top = cpuCard.Bottom + cardGap;
        gpuCard.Height = gpuHeight + perCard;
        gpuBody.Top = perCard / 2;
        ramCard.Top = (hasGpu ? gpuCard.Bottom : cpuCard.Bottom) + cardGap;
        ramCard.Height = ramHeight + Math.Max(0, extra - perCard * (hasGpu ? 2 : 1));
        ramBody.Top = (ramCard.Height - ramHeight) / 2;
    }

    private async void RefreshReadings(object sender, EventArgs e)
    {
        timer.Stop();
        pendingSample = Task.Run(() => sampler.Read());
        Snapshot data = await pendingSample;
        if (IsDisposed)
            return;

        cpuUsage.Text = Percent(data.CpuLoad);
        cpuMeter.UpdateValue(data.CpuLoad);
        string cpuReading = data.CpuCoreMax.HasValue ? "核心最高  " + Celsius(data.CpuCoreMax) : "核心温度不可读";
        if (!data.CpuCoreMax.HasValue && data.CpuPackage.HasValue)
            cpuReading = "封装温度  " + Celsius(data.CpuPackage);
        cpuTemperature.Text = cpuReading;
        help.SetToolTip(cpuTemperature, data.CoreDetails ?? data.SensorError ?? cpuReading);
        bool needsElevation = !administrator && !data.CpuCoreMax.HasValue && !data.CpuPackage.HasValue;
        elevate.Visible = needsElevation;
        cpuTemperature.Visible = !needsElevation;

        bool detectedGpu = data.GpuName != null;
        if (hasGpu != detectedGpu)
        {
            int currentHeight = WindowState == FormWindowState.Normal ? ClientSize.Height : RestoreBounds.Height;
            int extraHeight = Math.Max(0, currentHeight - MinimumHeight());
            hasGpu = detectedGpu;
            gpuCard.Visible = hasGpu;
            MinimumSize = new Size(minimumWidth, MinimumHeight());
            if (WindowState == FormWindowState.Normal)
                ClientSize = new Size(ClientSize.Width, MinimumHeight() + extraHeight);
            else
                restoreHeight = MinimumHeight() + extraHeight;
            FitCards();
        }

        gpuName.Text = data.GpuName ?? "";
        vramUsage.Text = Percent(data.VramLoad);
        vramMeter.UpdateValue(data.VramLoad);
        gpuTemperature.Text = "显卡核心  " + Celsius(data.GpuCore);
        vramTemperature.Text = (data.VramUsed.HasValue ? Capacity(data.VramUsed, data.VramTotal) + "    ·    " : "") +
            "显存温度  " + (data.VramTemperature.HasValue ? Celsius(data.VramTemperature) : "不可读");

        ramUsage.Text = Percent(data.RamLoad);
        ramSize.Text = Capacity(data.RamUsed, data.RamTotal);
        ramMeter.UpdateValue(data.RamLoad);
        timer.Start();
    }

    private void RestartAsAdministrator(object sender, LinkLabelLinkClickedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, Program.ElevationArgument) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (Win32Exception error)
        {
            const int operationCanceled = 1223;
            if (error.NativeErrorCode != operationCanceled)
                MessageBox.Show(this, error.Message, "无法以管理员身份启动", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        trayIcon.Visible = false;
        trayIcon.Dispose();
        trayImage.Dispose();
        trayMenu.Dispose();
        timer.Dispose();
        help.Dispose();
        if (pendingSample == null || pendingSample.IsCompleted)
            sampler.Dispose();
        else
            pendingSample.ContinueWith(completed => sampler.Dispose(), TaskScheduler.Default);
        base.OnFormClosed(e);
    }

    private void MoveToTray()
    {
        trayIcon.Visible = true;
        Hide();
    }

    private void RestoreWindow()
    {
        if (!Visible)
            Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        trayIcon.Visible = false;
        Activate();
    }

    private void AddTitleButton(int x, TitleAction action, string caption, Action invoke)
    {
        var button = new CaptionButton(action) { AccessibleName = caption,
            Bounds = new Rectangle(x, 7, 30, 29), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        button.Click += delegate { invoke(); };
        Controls.Add(button);
        help.SetToolTip(button, caption);
    }

    private Panel AddCard(int y, int height, out Panel body)
    {
        var panel = new Panel { Bounds = new Rectangle(14, y, 320, height), BackColor = Surface,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        body = new Panel { Bounds = new Rectangle(0, 0, 320, height),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        panel.Controls.Add(body);
        Controls.Add(panel);
        return panel;
    }

    private static FontFamily InstalledFont(params string[] names)
    {
        foreach (string name in names)
        {
            try { return new FontFamily(name); }
            catch (ArgumentException) { }
        }
        return SystemFonts.MessageBoxFont.FontFamily;
    }

    private static Label AddLabel(Control parent, string text, int x, int y, int width, int height, int size,
        Color color, bool bold = false, bool right = false, bool heading = false)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, width, height), ForeColor = color,
            Font = new Font(heading ? HeadingFont : bold ? SystemFonts.MessageBoxFont.FontFamily : BodyFont, size,
                bold ? FontStyle.Bold : FontStyle.Regular),
            TextAlign = right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, UseMnemonic = false };
        if (right)
            label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        parent.Controls.Add(label);
        return label;
    }

    private static Meter AddMeter(Control parent, int y, Color color)
    {
        var meter = new Meter(color) { Bounds = new Rectangle(12, y, 296, 3), BackColor = Track,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        parent.Controls.Add(meter);
        return meter;
    }

    private static string Percent(double? value) { return value.HasValue ? value.Value.ToString("0") + "%" : "—"; }
    private static string Celsius(double? value) { return value.HasValue ? value.Value.ToString("0") + " °C" : "—"; }
    private static string Capacity(double? used, double? total)
    {
        return used.HasValue && total.HasValue ? string.Format("{0:0.0} / {1:0.0} GiB", used.Value, total.Value) : "—";
    }

    private void DragWindow(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr handle, uint message, uint action, IntPtr details);

    private enum TitleAction { Tray, Minimize, Close }

    private sealed class CaptionButton : Button
    {
        private readonly TitleAction action;
        private bool hovered;

        public CaptionButton(TitleAction action)
        {
            this.action = action;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Background);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.TranslateTransform(Width / 2f, Height / 2f);
            float scale = DeviceDpi / 96f;
            e.Graphics.ScaleTransform(scale, scale);
            if (hovered)
                using (var highlight = new SolidBrush(Surface)) e.Graphics.FillEllipse(highlight, -11, -11, 22, 22);

            using (var pen = new Pen(Color.White, 1.5f))
            {
                pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                switch (action)
                {
                    case TitleAction.Tray:
                        e.Graphics.DrawLine(pen, 0, -7, 0, 2);
                        e.Graphics.DrawLines(pen, new[] { new Point(-3, -1), new Point(0, 2), new Point(3, -1) });
                        e.Graphics.DrawLines(pen, new[] { new Point(-6, 2), new Point(-6, 6), new Point(6, 6), new Point(6, 2) });
                        break;
                    case TitleAction.Minimize:
                        e.Graphics.DrawLine(pen, -6, 1, 6, 1);
                        break;
                    case TitleAction.Close:
                        e.Graphics.DrawArc(pen, -6, -5, 12, 12, -50, 280);
                        e.Graphics.DrawLine(pen, 0, -8, 0, -1);
                        break;
                }
                if (Focused && ShowFocusCues)
                    e.Graphics.DrawLine(pen, -2, 10, 2, 10);
            }
        }
    }

    private sealed class Meter : Control
    {
        private readonly Color accent;
        private double fraction;

        public Meter(Color color) { accent = color; DoubleBuffered = true; }

        public void UpdateValue(double? value)
        {
            fraction = Math.Min(1, Math.Max(0, value.GetValueOrDefault() / 100));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var brush = new SolidBrush(accent))
                e.Graphics.FillRectangle(brush, 0, 0, (int)Math.Round(Width * fraction), Height);
        }
    }
}
