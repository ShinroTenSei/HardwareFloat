using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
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
        using (var window = new MonitorWindow())
            Application.Run(window);
        return 0;
    }

    private static string Number(double? value)
    {
        return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "unavailable";
    }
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

    private readonly HardwareSampler sampler = new HardwareSampler();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 2000 };
    private readonly ToolTip help = new ToolTip { AutoPopDelay = 20000, InitialDelay = 550 };
    private readonly bool administrator = HardwareSampler.IsAdministrator();
    private readonly Label cpuUsage, cpuTemperature, gpuName, vramUsage, gpuTemperature, vramTemperature, ramUsage, ramSize;
    private readonly Panel cpuCard, gpuCard, ramCard;
    private readonly LinkLabel elevate;
    private readonly Meter cpuMeter, vramMeter, ramMeter;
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
        Font = SystemFonts.MessageBoxFont;
        BackColor = Background;
        ForeColor = Ink;
        TopMost = true;
        Opacity = 0.88;
        KeyPreview = true;

        Label title = AddLabel(this, "HardwareFloat", 14, 6, 274, 33, 13, Ink, bold: true);
        title.MouseDown += DragWindow;
        MouseDown += DragWindow;

        var close = new Button { Text = "×", AccessibleName = "关闭浮窗", FlatStyle = FlatStyle.Flat, ForeColor = Ink,
            BackColor = Background, Bounds = new Rectangle(302, 7, 32, 31), Font = new Font("Segoe UI", 14), Cursor = Cursors.Hand };
        close.FlatAppearance.BorderSize = 0;
        close.FlatAppearance.MouseOverBackColor = Surface;
        close.Click += delegate { Close(); };
        Controls.Add(close);
        help.SetToolTip(close, "关闭浮窗（Esc）");
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

        Panel cpu = AddCard(45, 69);
        cpuCard = cpu;
        AddLabel(cpu, "CPU 使用率", 12, 5, 130, 23, 10, Blue, bold: true);
        cpuUsage = AddLabel(cpu, "—", 12, 26, 90, 28, 16, Ink, bold: true);
        cpuTemperature = AddLabel(cpu, "核心最高  —", 112, 26, 195, 28, 10, Muted, right: true);
        elevate = new LinkLabel { Text = "管理员授权测温", Bounds = cpuTemperature.Bounds, TextAlign = ContentAlignment.MiddleRight,
            LinkColor = Blue, ActiveLinkColor = Ink, Font = cpuTemperature.Font, Visible = false, TabStop = true };
        elevate.LinkClicked += RestartAsAdministrator;
        cpu.Controls.Add(elevate);
        elevate.BringToFront();
        cpuMeter = AddMeter(cpu, 57, Blue);

        Panel gpu = AddCard(122, 112);
        gpuCard = gpu;
        AddLabel(gpu, "显存使用率", 12, 5, 132, 23, 10, Green, bold: true);
        gpuName = AddLabel(gpu, "正在读取显卡", 12, 27, 296, 20, 9, Muted);
        gpuName.AutoEllipsis = true;
        vramUsage = AddLabel(gpu, "—", 12, 46, 85, 28, 16, Ink, bold: true);
        gpuTemperature = AddLabel(gpu, "—", 99, 46, 208, 28, 10, Muted, right: true);
        vramMeter = AddMeter(gpu, 76, Green);
        vramTemperature = AddLabel(gpu, "显存温度  —", 12, 83, 296, 23, 9, Muted);

        Panel ram = AddCard(242, 63);
        ramCard = ram;
        AddLabel(ram, "内存使用率", 12, 4, 132, 21, 10, Lavender, bold: true);
        ramUsage = AddLabel(ram, "—", 12, 23, 92, 27, 16, Ink, bold: true);
        ramSize = AddLabel(ram, "—", 111, 23, 196, 27, 10, Muted, right: true);
        ramMeter = AddMeter(ram, 52, Lavender);

        ResumeLayout(false);
        timer.Tick += RefreshReadings;
        Shown += RefreshReadings;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Rectangle desktop = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(Math.Max(desktop.Left, desktop.Right - Width - 22), desktop.Top + 22);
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
        elevate.Visible = !administrator && !data.CpuCoreMax.HasValue && !data.CpuPackage.HasValue;
        cpuTemperature.Visible = !elevate.Visible;

        gpuCard.Visible = data.GpuName != null;
        ramCard.Top = (gpuCard.Visible ? gpuCard.Bottom : cpuCard.Bottom) + (gpuCard.Top - cpuCard.Bottom);
        int requiredHeight = ramCard.Bottom + cpuCard.Left;
        if (ClientSize.Height != requiredHeight)
            ClientSize = new Size(ClientSize.Width, requiredHeight);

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
            Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" });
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
        timer.Dispose();
        help.Dispose();
        if (pendingSample == null || pendingSample.IsCompleted)
            sampler.Dispose();
        else
            pendingSample.ContinueWith(completed => sampler.Dispose(), TaskScheduler.Default);
        base.OnFormClosed(e);
    }

    private Panel AddCard(int y, int height)
    {
        var panel = new Panel { Bounds = new Rectangle(14, y, 320, height), BackColor = Surface };
        Controls.Add(panel);
        return panel;
    }

    private static Label AddLabel(Control parent, string text, int x, int y, int width, int height, int size,
        Color color, bool bold = false, bool right = false)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, width, height), ForeColor = color,
            Font = new Font(SystemFonts.MessageBoxFont.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular),
            TextAlign = right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, UseMnemonic = false };
        parent.Controls.Add(label);
        return label;
    }

    private static Meter AddMeter(Control parent, int y, Color color)
    {
        var meter = new Meter(color) { Bounds = new Rectangle(12, y, 296, 3), BackColor = Track };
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
