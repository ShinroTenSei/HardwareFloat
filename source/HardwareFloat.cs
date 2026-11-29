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
                    "CPU package °C=" + Number(s.CpuPackage), "CPU highest core MHz=" + Number(s.CpuClockMaxMHz),
                    "CPU session peak MHz=" + Number(s.CpuClockPeakMHz),
                    "RAM usage %=" + Number(s.RamLoad),
                    "GPU=" + (s.GpuName ?? "unavailable"), "GPU core °C=" + Number(s.GpuCore),
                    "VRAM usage %=" + Number(s.VramLoad), "VRAM used GiB=" + Number(s.VramUsed),
                    "VRAM total GiB=" + Number(s.VramTotal),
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
    private static readonly Color Track = Color.FromArgb(64, 79, 98);
    private static readonly Color CompactTrack = Color.FromArgb(49, 63, 82);
    private static readonly Color Ink = Color.FromArgb(241, 246, 252);
    private static readonly Color Muted = Color.FromArgb(196, 208, 222);
    private static readonly Color Blue = Color.FromArgb(117, 190, 255);
    private static readonly Color Green = Color.FromArgb(105, 221, 175);
    private static readonly Color Lavender = Color.FromArgb(191, 165, 255);
    private static readonly Color Red = Color.FromArgb(255, 119, 128);
    private static readonly Color TemperatureEndpoint = Color.FromArgb(137, 156, 180);
    private const int CompactThreshold = 270;
    private const int SampleIntervalMilliseconds = 500;
    private const double TemperatureScaleCelsius = 100;
    private static readonly FontFamily BodyFont = InstalledFont("Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI");
    private static readonly FontFamily HeadingFont = InstalledFont("Arial Rounded MT Bold", "Segoe UI Semibold", "Segoe UI");

    private readonly HardwareSampler sampler = new HardwareSampler();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = SampleIntervalMilliseconds };
    private readonly ToolTip help = new ToolTip { AutoPopDelay = 20000, InitialDelay = 550 };
    private readonly bool administrator = HardwareSampler.IsAdministrator();
    private readonly Label cpuUsage, cpuTemperature, cpuFrequency, gpuName, vramUsage, gpuTemperature, vramSize, ramUsage, ramSize;
    private readonly Panel titlebar, compactPanel;
    private readonly Panel cpuCard, gpuCard, ramCard;
    private readonly Panel cpuBody, gpuBody, ramBody;
    private readonly Label compactCpuLabel, compactGpuLabel, compactRamLabel;
    private readonly LinkLabel elevate;
    private readonly Meter cpuMeter, cpuTemperatureMeter, vramMeter, gpuTemperatureMeter, ramMeter;
    private readonly NotifyIcon trayIcon;
    private readonly Icon trayImage;
    private readonly Bitmap brandImage;
    private readonly ContextMenuStrip trayMenu, compactMenu;
    private int cpuHeight, gpuHeight, ramHeight, cardGap, windowMargin, expandedWidth, expandedHeight;
    private bool layoutReady, compact, hasGpu = true;
    private bool inSizingLoop, sizingStartedCompact;
    private bool? sizingMode;
    private Task<Snapshot> pendingSample;

    public MonitorWindow()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(368, 375);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Text = "HardwareFloat";
        Font = new Font(BodyFont, 10);
        BackColor = Background;
        ForeColor = Ink;
        TopMost = true;
        Opacity = 0.88;
        KeyPreview = true;
        ResizeRedraw = true;

        titlebar = new Panel { Bounds = new Rectangle(0, 7, 368, 36), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        Controls.Add(titlebar);
        using (var logo = ReadIcon(new Size(48, 48))) brandImage = logo.ToBitmap();
        var brand = new PictureBox { Image = brandImage, Bounds = new Rectangle(13, 6, 25, 25), SizeMode = PictureBoxSizeMode.Zoom };
        titlebar.Controls.Add(brand);
        Label title = AddLabel(titlebar, "HardwareFloat", 43, 2, 217, 32, 14, Ink, heading: true);
        title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        title.AutoEllipsis = true;
        brand.MouseDown += DragWindow;
        titlebar.MouseDown += DragWindow;
        title.MouseDown += DragWindow;
        MouseDown += DragWindow;

        AddTitleButton(262, TitleAction.Tray, "最小化到托盘", MoveToTray);
        AddTitleButton(293, TitleAction.Minimize, "最小化", delegate { WindowState = FormWindowState.Minimized; });
        AddTitleButton(324, TitleAction.Close, "关闭浮窗（Esc）", Close);
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

        cpuCard = AddCard(45, 103, out cpuBody);
        Panel cpu = cpuBody;
        AddLabel(cpu, "CPU 使用率", 12, 4, 130, 22, 11, Blue);
        cpuUsage = AddLabel(cpu, "—", 12, 27, 80, 28, 17, Ink, bold: true);
        cpuTemperature = AddLabel(cpu, "核心最高  —", 92, 27, 236, 28, 11, Muted, right: true);
        cpuFrequency = AddLabel(cpu, Frequency(null, null), 12, 75, 326, 23, 11, Muted);
        cpuFrequency.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        elevate = new LinkLabel { Text = "管理员授权", Bounds = new Rectangle(144, 4, 184, 25), TextAlign = ContentAlignment.MiddleRight,
            LinkColor = Blue, ActiveLinkColor = Ink, Font = cpuFrequency.Font, Visible = false, TabStop = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        elevate.LinkClicked += RestartAsAdministrator;
        cpu.Controls.Add(elevate);
        elevate.BringToFront();
        help.SetToolTip(elevate, "启用 CPU 核心频率和温度读数");
        gpuCard = AddCard(156, 129, out gpuBody);
        Panel gpu = gpuBody;
        AddLabel(gpu, "GPU", 12, 4, 132, 22, 11, Green);
        gpuName = AddLabel(gpu, "正在读取显卡", 12, 27, 316, 22, 10, Muted);
        gpuName.AutoEllipsis = true;
        gpuName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        vramUsage = AddLabel(gpu, "—", 12, 51, 96, 29, 17, Ink, bold: true);
        gpuTemperature = AddLabel(gpu, "—", 108, 51, 220, 29, 11, Muted, right: true);
        vramSize = AddLabel(gpu, "—", 12, 100, 316, 24, 10, Muted);
        vramSize.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        vramSize.AutoEllipsis = true;

        ramCard = AddCard(293, 68, out ramBody);
        Panel ram = ramBody;
        AddLabel(ram, "内存使用率", 12, 2, 132, 23, 11, Lavender);
        ramUsage = AddLabel(ram, "—", 12, 26, 96, 28, 17, Ink, bold: true);
        ramSize = AddLabel(ram, "—", 108, 26, 220, 28, 11, Muted, right: true);
        compactPanel = new Panel { Bounds = new Rectangle(7, 4, 354, 71),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Visible = false };
        Controls.Add(compactPanel);
        compactPanel.MouseDown += DragWindow;
        compactCpuLabel = AddCompactLabel("CPU", 0);
        compactGpuLabel = AddCompactLabel("GPU", 28);
        compactRamLabel = AddCompactLabel("RAM", 56);

        cpuMeter = AddMeter(Blue);
        cpuTemperatureMeter = AddMeter(Red, temperature: true);
        vramMeter = AddMeter(Green);
        gpuTemperatureMeter = AddMeter(Red, temperature: true);
        ramMeter = AddMeter(Lavender);

        compactMenu = new ContextMenuStrip { Font = Font };
        compactMenu.Items.Add("展开常规窗口", null, delegate { Size = new Size(ScalePixels(368), expandedHeight); });
        compactMenu.Items.Add("最小化到托盘", null, delegate { MoveToTray(); });
        compactMenu.Items.Add("退出", null, delegate { Close(); });
        compactPanel.ContextMenuStrip = compactMenu;

        trayMenu = new ContextMenuStrip { Font = Font };
        trayMenu.Items.Add("显示浮窗", null, delegate { RestoreWindow(); });
        trayMenu.Items.Add("退出", null, delegate { Close(); });
        trayImage = ReadIcon(SystemInformation.SmallIconSize);
        trayIcon = new NotifyIcon { Text = "HardwareFloat", Icon = trayImage, ContextMenuStrip = trayMenu };
        trayIcon.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) RestoreWindow(); };

        ResumeLayout(false);
        timer.Tick += RefreshReadings;
        Shown += delegate(object sender, EventArgs e)
        {
            timer.Start();
            RefreshReadings(sender, e);
        };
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
        expandedWidth = ClientSize.Width;
        expandedHeight = ClientSize.Height;
        layoutReady = true;
        MinimumSize = new Size(ScalePixels(156), ScalePixels(50));
        LayoutWindow();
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
        const int wmSizing = 0x0214;
        const int wmEnterSizeMove = 0x0231;
        const int wmExitSizeMove = 0x0232;
        if (Program.RestoreMessage != 0 && message.Msg == Program.RestoreMessage)
        {
            RestoreWindow();
            return;
        }

        if (message.Msg == wmEnterSizeMove)
        {
            inSizingLoop = true;
            sizingStartedCompact = compact;
            sizingMode = null;
        }
        else if (message.Msg == wmExitSizeMove)
        {
            inSizingLoop = false;
            sizingMode = null;
        }

        base.WndProc(ref message);
        if (message.Msg == wmSizing && layoutReady)
        {
            var rectangle = (SizingRectangle)Marshal.PtrToStructure(message.LParam, typeof(SizingRectangle));
            SizeWindowFromEdge(ref rectangle, message.WParam.ToInt32());
            Marshal.StructureToPtr(rectangle, message.LParam, false);
            message.Result = new IntPtr(1);
        }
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
            LayoutWindow();
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (layoutReady && WindowState == FormWindowState.Normal && (specified & BoundsSpecified.Size) != 0)
        {
            height = HeightForWidth(width, height);
            specified |= BoundsSpecified.Height;
        }
        base.SetBoundsCore(x, y, width, height, specified);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Color.FromArgb(113, 130, 153)))
        {
            int inset = ScalePixels(3);
            int bottom = ClientSize.Height - inset - 1;
            int right = ClientSize.Width - inset - 1;
            for (int size = 3; size <= 6; size += 3)
            {
                int length = ScalePixels(size);
                e.Graphics.DrawLine(pen, inset, bottom - length, inset + length, bottom);
                e.Graphics.DrawLine(pen, right - length, bottom, right, bottom - length);
            }
        }
    }

    private int ScalePixels(int pixels)
    {
        return (int)Math.Round(pixels * DeviceDpi / 96.0);
    }

    private int CompactHeight()
    {
        return ScalePixels(hasGpu ? 86 : 58);
    }

    private int DetailedMinimumHeight()
    {
        return cpuCard.Top + cpuHeight + ramHeight + cardGap + windowMargin + (hasGpu ? gpuHeight + cardGap : 0);
    }

    private int HeightForWidth(int width, int height)
    {
        return width < ScalePixels(CompactThreshold) ? CompactHeight() :
            Math.Max(DetailedMinimumHeight(), compact ? expandedHeight : height);
    }

    private void SizeWindowFromEdge(ref SizingRectangle rectangle, int edge)
    {
        int width = rectangle.Right - rectangle.Left;
        int height = rectangle.Bottom - rectangle.Top;
        int wideThreshold = ScalePixels(CompactThreshold);
        bool movesVertically = edge != 1 && edge != 2;
        bool startedCompact = inSizingLoop ? sizingStartedCompact : compact;
        bool shortEnough = movesVertically && height < DetailedMinimumHeight() - ScalePixels(20);
        bool tallEnough = movesVertically && height > CompactHeight() + ScalePixels(30);
        bool useCompact = sizingMode ?? (startedCompact ? width < wideThreshold && !tallEnough : width < wideThreshold || shortEnough);

        // Keep a single mode switch per native drag; changing the rectangle also moves the grip.
        if (inSizingLoop && useCompact != startedCompact)
            sizingMode = useCompact;
        if (useCompact)
        {
            width = width < wideThreshold ? Math.Max(ScalePixels(156), width) : ScalePixels(176);
            height = CompactHeight();
        }
        else
        {
            width = width >= wideThreshold ? width : Math.Max(wideThreshold, expandedWidth);
            height = Math.Max(DetailedMinimumHeight(), startedCompact ? expandedHeight : height);
        }

        if (edge == 1 || edge == 4 || edge == 7)
            rectangle.Left = rectangle.Right - width;
        else
            rectangle.Right = rectangle.Left + width;
        if (edge >= 3 && edge <= 5)
            rectangle.Top = rectangle.Bottom - height;
        else
            rectangle.Bottom = rectangle.Top + height;
    }

    private void LayoutWindow()
    {
        compact = ClientSize.Width < ScalePixels(CompactThreshold);
        titlebar.Visible = !compact;
        cpuCard.Visible = !compact;
        ramCard.Visible = !compact;
        gpuCard.Visible = !compact && hasGpu;
        vramMeter.Visible = hasGpu;
        gpuTemperatureMeter.Visible = hasGpu;
        compactPanel.Visible = compact;
        ContextMenuStrip = compact ? compactMenu : null;
        if (compact)
            FitCompactReadings();
        else
        {
            expandedWidth = ClientSize.Width;
            expandedHeight = ClientSize.Height;
            FitCards();
        }
    }

    private void FitCompactReadings()
    {
        compactGpuLabel.Visible = hasGpu;
        int labelWidth = Math.Max(ScalePixels(36), TextRenderer.MeasureText("RAM", compactRamLabel.Font).Width + ScalePixels(2));
        int ramTop = hasGpu ? 56 : 28;
        compactCpuLabel.SetBounds(ScalePixels(2), 0, labelWidth, ScalePixels(15));
        compactGpuLabel.SetBounds(ScalePixels(2), ScalePixels(28), labelWidth, ScalePixels(15));
        compactRamLabel.SetBounds(ScalePixels(2), ScalePixels(ramTop), labelWidth, ScalePixels(15));
        compactPanel.Height = compactRamLabel.Bottom;
        int labelGap = ScalePixels(4);
        int top = compactPanel.Top + labelGap;
        PlaceMeter(cpuMeter, top + compactCpuLabel.Bottom);
        PlaceMeter(cpuTemperatureMeter, cpuMeter.Top + ScalePixels(4));
        PlaceMeter(vramMeter, top + compactGpuLabel.Bottom);
        PlaceMeter(gpuTemperatureMeter, vramMeter.Top + ScalePixels(4));
        PlaceMeter(ramMeter, top + compactRamLabel.Bottom);
    }

    private void FitCards()
    {
        int extra = Math.Max(0, ClientSize.Height - DetailedMinimumHeight());
        int perCard = extra / (hasGpu ? 3 : 2);
        cpuCard.Height = cpuHeight + perCard;
        cpuBody.Top = perCard / 2;
        gpuCard.Top = cpuCard.Bottom + cardGap;
        gpuCard.Height = gpuHeight + perCard;
        gpuBody.Top = perCard / 2;
        ramCard.Top = (hasGpu ? gpuCard.Bottom : cpuCard.Bottom) + cardGap;
        ramCard.Height = ramHeight + Math.Max(0, extra - perCard * (hasGpu ? 2 : 1));
        ramBody.Top = (ramCard.Height - ramHeight) / 2;

        int labelGap = ScalePixels(5);
        int cpuTop = cpuCard.Top + cpuBody.Top;
        int gpuTop = gpuCard.Top + gpuBody.Top;
        int ramTop = ramCard.Top + ramBody.Top;
        PlaceMeter(cpuMeter, cpuTop + Math.Max(cpuUsage.Bottom, cpuTemperature.Bottom) + labelGap);
        PlaceMeter(cpuTemperatureMeter, cpuMeter.Top + ScalePixels(6));
        cpuFrequency.Top = cpuTemperatureMeter.Bottom - cpuTop + labelGap;
        PlaceMeter(vramMeter, gpuTop + Math.Max(vramUsage.Bottom, gpuTemperature.Bottom) + labelGap);
        PlaceMeter(gpuTemperatureMeter, vramMeter.Top + ScalePixels(6));
        vramSize.Top = gpuTemperatureMeter.Bottom - gpuTop + labelGap;
        PlaceMeter(ramMeter, ramTop + Math.Max(ramUsage.Bottom, ramSize.Bottom) + labelGap);
    }

    private async void RefreshReadings(object sender, EventArgs e)
    {
        if (pendingSample != null)
            return;

        pendingSample = Task.Run(() => sampler.Read());
        try
        {
            Snapshot data = await pendingSample;
            if (!IsDisposed)
                ApplyReadings(data);
        }
        finally { pendingSample = null; }
    }

    private void ApplyReadings(Snapshot data)
    {
        UpdateMeters(data);
        cpuUsage.Text = Percent(data.CpuLoad);
        cpuTemperature.Text = (data.CpuCoreMax.HasValue || !data.CpuPackage.HasValue ? "核心最高  " : "封装温度  ") +
            Celsius(data.CpuCoreMax ?? data.CpuPackage);
        help.SetToolTip(cpuTemperature, data.CoreDetails ?? "最高核心温度，缺少核心读数时显示封装温度");
        cpuFrequency.Text = Frequency(data.CpuClockMaxMHz, data.CpuClockPeakMHz);
        help.SetToolTip(cpuFrequency, "Current fastest core / peak since launch" +
            (data.CpuClockDetails == null ? "" : "\r\n\r\n" + data.CpuClockDetails));
        elevate.Visible = !administrator && (!data.CpuClockMaxMHz.HasValue ||
            (!data.CpuCoreMax.HasValue && !data.CpuPackage.HasValue));

        bool detectedGpu = data.GpuName != null;
        if (hasGpu != detectedGpu)
        {
            int extraHeight = Math.Max(0, expandedHeight - DetailedMinimumHeight());
            hasGpu = detectedGpu;
            expandedHeight = DetailedMinimumHeight() + extraHeight;
            if (WindowState == FormWindowState.Normal)
            {
                Size = new Size(Width, expandedHeight);
                LayoutWindow();
            }
        }

        gpuName.Text = data.GpuName ?? "";
        vramUsage.Text = Percent(data.VramLoad, "0.#");
        gpuTemperature.Text = "显卡核心  " + Celsius(data.GpuCore);
        vramSize.Text = Capacity(data.VramUsed, data.VramTotal);

        ramUsage.Text = Percent(data.RamLoad, "0.#");
        ramSize.Text = Capacity(data.RamUsed, data.RamTotal);
    }

    private void UpdateMeters(Snapshot data)
    {
        double? cpuHeat = data.CpuCoreMax ?? data.CpuPackage;
        cpuMeter.UpdatePercent(data.CpuLoad);
        cpuTemperatureMeter.UpdateCelsius(cpuHeat);
        vramMeter.UpdatePercent(data.VramLoad);
        gpuTemperatureMeter.UpdateCelsius(data.GpuCore);
        ramMeter.UpdatePercent(data.RamLoad);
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
        brandImage.Dispose();
        trayMenu.Dispose();
        compactMenu.Dispose();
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
            Bounds = new Rectangle(x, 1, 30, 29), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        button.Click += delegate { invoke(); };
        titlebar.Controls.Add(button);
        help.SetToolTip(button, caption);
    }

    private Panel AddCard(int y, int height, out Panel body)
    {
        var panel = new Panel { Bounds = new Rectangle(14, y, ClientSize.Width - 28, height), BackColor = Surface,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        body = new Panel { Bounds = new Rectangle(0, 0, panel.ClientSize.Width, height),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        panel.Controls.Add(body);
        Controls.Add(panel);
        return panel;
    }

    private static Icon ReadIcon(Size size)
    {
        using (Stream stream = typeof(MonitorWindow).Assembly.GetManifestResourceStream("HardwareFloat.Tray.ico"))
            return new Icon(stream, size);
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

    private Label AddCompactLabel(string text, int y)
    {
        Label label = AddLabel(compactPanel, text, 2, y, 29, 15, 8, Ink, bold: true);
        label.MouseDown += DragWindow;
        return label;
    }

    private Meter AddMeter(Color color, bool temperature = false)
    {
        var meter = new Meter(color, temperature);
        Controls.Add(meter);
        meter.BringToFront();
        return meter;
    }

    private void PlaceMeter(Meter meter, int top)
    {
        meter.BackColor = compact ? CompactTrack : Track;
        meter.SetBounds(0, top, ClientSize.Width, ScalePixels(compact ? 3 : 4));
    }

    private static string Percent(double? value, string format = "0")
    {
        if (!value.HasValue)
            return "—";
        string text = value.Value.ToString(format);
        return value.Value < 100 && text == "100" ? "<100%" : text + "%";
    }
    private static string Celsius(double? value)
    {
        if (!value.HasValue)
            return "—";
        double celsius = value.Value;
        if (celsius < TemperatureScaleCelsius && Math.Round(celsius, 1) >= TemperatureScaleCelsius)
            return "<100 °C";
        return celsius.ToString("0.#") + " °C";
    }
    private static string Frequency(double? currentMHz, double? peakMHz)
    {
        string current = currentMHz.HasValue ? (currentMHz.Value / 1000).ToString("0.0") : "—";
        string peak = peakMHz.HasValue ? (peakMHz.Value / 1000).ToString("0.0") : "—";
        return "当前频率/最高频率  " + current + "/" + peak + "GHz";
    }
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

    [StructLayout(LayoutKind.Sequential)]
    private struct SizingRectangle
    {
        public int Left, Top, Right, Bottom;
    }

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
        private readonly bool temperature;
        private double fraction;

        public Meter(Color color, bool temperature)
        {
            accent = color;
            this.temperature = temperature;
            SetStyle(ControlStyles.Opaque, true);
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        public void UpdatePercent(double? percent) { UpdateFraction(percent.GetValueOrDefault() / 100.0); }

        public void UpdateCelsius(double? celsius) { UpdateFraction(celsius.GetValueOrDefault() / TemperatureScaleCelsius); }

        private void UpdateFraction(double value)
        {
            double next = Math.Min(1, Math.Max(0, value));
            if (next == fraction)
                return;
            fraction = next;
            Invalidate();
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x84) // WM_NCHITTEST: keep the window resize edges interactive.
                message.Result = new IntPtr(-1); // HTTRANSPARENT
            else
                base.WndProc(ref message);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width == 0 || Height == 0)
                return;

            bool full = fraction >= 1.0;
            // Rounding to a pixel must never show a full bar before the reading reaches its limit.
            int fillWidth = full ? Width : Math.Min(Width - 1, (int)Math.Round(Width * fraction));
            using (var brush = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(brush, fillWidth, 0, Width - fillWidth, Height);
            using (var brush = new SolidBrush(accent))
                e.Graphics.FillRectangle(brush, 0, 0, fillWidth, Height);
            if (temperature && !full)
                using (var brush = new SolidBrush(TemperatureEndpoint))
                    e.Graphics.FillRectangle(brush, Width - 1, 0, 1, Height);
        }
    }
}
