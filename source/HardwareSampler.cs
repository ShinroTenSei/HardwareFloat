using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

internal sealed class Snapshot
{
    public double? CpuLoad, CpuCoreMax, CpuPackage, CpuClockMaxMHz, CpuClockPeakMHz, RamLoad, RamUsed, RamTotal;
    public double? GpuCore, VramLoad, VramUsed, VramTotal;
    public string GpuName, CoreDetails, CpuClockDetails, SensorError;
}

internal sealed class HardwareSampler : IDisposable
{
    private const double BytesPerGiB = 1073741824.0;
    private static readonly Regex CoreName = new Regex(@"^(?:(?:CPU )?Core|[PE]-Core)(?: #[0-9]+)?$", RegexOptions.CultureInvariant);
    private readonly Computer computer = new Computer { IsCpuEnabled = true };
    private bool opened;
    private bool gpuDiscoveryAttempted;
    private ulong? previousIdle, previousTotal;
    private double? peakCpuClockMHz;

    public static bool IsAdministrator()
    {
        using (var identity = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public Snapshot Read()
    {
        var result = new Snapshot();
        ulong idle, kernel, user;
        if (GetSystemTimes(out idle, out kernel, out user))
        {
            // Windows includes idle time in the kernel count.
            // shortcut: GetSystemTimes reads one processor group on machines above 64 logical CPUs.
            ulong total = kernel + user;
            if (previousTotal.HasValue && total > previousTotal.Value && idle >= previousIdle.Value)
            {
                ulong elapsed = total - previousTotal.Value;
                ulong idleElapsed = idle - previousIdle.Value;
                if (idleElapsed <= elapsed)
                    result.CpuLoad = 100.0 * (elapsed - idleElapsed) / elapsed;
            }
            previousTotal = total;
            previousIdle = idle;
        }

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        if (GlobalMemoryStatusEx(ref memory) && memory.TotalPhysical > 0 && memory.AvailablePhysical <= memory.TotalPhysical)
        {
            ulong used = memory.TotalPhysical - memory.AvailablePhysical;
            result.RamLoad = 100.0 * used / memory.TotalPhysical;
            result.RamUsed = used / BytesPerGiB;
            result.RamTotal = memory.TotalPhysical / BytesPerGiB;
        }

        try
        {
            if (!opened)
            {
                computer.Open();
                opened = true;
            }

            foreach (IHardware cpu in computer.Hardware.Where(device => device.HardwareType == HardwareType.Cpu))
            {
                cpu.Update();
                ISensor[] cores = cpu.Sensors.Where(sensor => IsTemperature(sensor) && CoreName.IsMatch(sensor.Name)).ToArray();
                result.CpuCoreMax = new[] { result.CpuCoreMax,
                    cores.Select(sensor => (double?)sensor.Value.Value).DefaultIfEmpty().Max() }.Max();
                result.CpuPackage = new[] { result.CpuPackage, Temperature(cpu, "CPU Package", "Core (Tdie)",
                    "CPU (Tctl/Tdie)", "Core (Tctl/Tdie)") }.Max();
                result.CoreDetails = AppendCoreReadings(result.CoreDetails, cores, 1, "0", " °C");

                // Intel reports a reference clock if it cannot read the live multiplier.
                // Bus Speed only appears after a successful multiplier read.
                if (cpu.Name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) < 0 ||
                    cpu.Sensors.Any(sensor => sensor.SensorType == SensorType.Clock && sensor.Name == "Bus Speed" && sensor.Value > 0))
                {
                    ISensor[] clocks = cpu.Sensors.Where(sensor => sensor.SensorType == SensorType.Clock &&
                        CoreName.IsMatch(sensor.Name) && sensor.Value > 0 && !float.IsInfinity(sensor.Value.Value)).ToArray();
                    result.CpuClockMaxMHz = new[] { result.CpuClockMaxMHz,
                        clocks.Select(sensor => (double?)sensor.Value.Value).DefaultIfEmpty().Max() }.Max();
                    result.CpuClockDetails = AppendCoreReadings(result.CpuClockDetails, clocks, 1000, "0.00", " GHz");
                }
            }
        }
        catch (Exception error)
        {
            result.SensorError = "CPU: " + error.GetType().Name + ": " + error.Message;
        }
        if (result.CpuClockMaxMHz > peakCpuClockMHz.GetValueOrDefault())
            peakCpuClockMHz = result.CpuClockMaxMHz;
        result.CpuClockPeakMHz = peakCpuClockMHz;

        if (!opened)
            return result;

        try
        {
            if (!gpuDiscoveryAttempted)
            {
                // Discover graphics after opening the CPU group so it can keep running on its own.
                gpuDiscoveryAttempted = true;
                computer.IsGpuEnabled = true;
            }

            IHardware[] graphics = computer.Hardware.Where(device => device.HardwareType == HardwareType.GpuNvidia ||
                device.HardwareType == HardwareType.GpuAmd || device.HardwareType == HardwareType.GpuIntel)
                .OrderBy(device => device.HardwareType == HardwareType.GpuNvidia ? 0 : device.HardwareType == HardwareType.GpuAmd ? 1 : 2).ToArray();

            foreach (IHardware gpu in graphics)
            {
                gpu.Update();
                // Prefer the Windows dedicated allocation for this adapter. Some drivers expose
                // its capacity only through their own GPU Memory Total sensor.
                double? vendorTotal = MemoryMiB(gpu, "GPU Memory Total");
                double? used = MemoryMiB(gpu, "D3D Dedicated Memory Used");
                double? total = MemoryMiB(gpu, "D3D Dedicated Memory Total");
                if (!(total > 0))
                    total = vendorTotal;
                if (!used.HasValue || !(total > 0))
                {
                    used = MemoryMiB(gpu, "GPU Memory Used");
                    total = vendorTotal;
                }
                double? core = Temperature(gpu, "GPU Core", "GPU Edge", "GPU Temperature");

                if (result.GpuName == null || (total > 0 && used.HasValue))
                {
                    result.GpuName = gpu.Name;
                    result.GpuCore = core;
                    if (total > 0 && used.HasValue)
                    {
                        result.VramLoad = Math.Min(100.0, 100.0 * used.Value / total.Value);
                        result.VramUsed = used.Value / 1024.0;
                        result.VramTotal = total.Value / 1024.0;
                        break;
                    }
                }
            }
        }
        catch (Exception error)
        {
            result.SensorError = (result.SensorError == null ? "" : result.SensorError + " | ") +
                "GPU: " + error.GetType().Name + ": " + error.Message;
        }
        return result;
    }

    private static bool IsTemperature(ISensor sensor)
    {
        return sensor.SensorType == SensorType.Temperature && sensor.Value >= -40 && sensor.Value <= 150;
    }

    private static string AppendCoreReadings(string existing, ISensor[] sensors, double divisor, string format, string unit)
    {
        if (sensors.Length == 0)
            return existing;
        string lines = string.Join("\r\n", sensors.Select(sensor => sensor.Name + "  " +
            (sensor.Value.Value / divisor).ToString(format, CultureInfo.CurrentCulture) + unit));
        return existing == null ? lines : existing + "\r\n" + lines;
    }

    private static double? Temperature(IHardware device, params string[] names)
    {
        return device.Sensors.Where(sensor => IsTemperature(sensor) && names.Contains(sensor.Name))
            .Select(sensor => (double?)sensor.Value.Value).DefaultIfEmpty().Max();
    }

    private static double? MemoryMiB(IHardware device, string name)
    {
        return device.Sensors.Where(sensor => sensor.SensorType == SensorType.SmallData && sensor.Name == name &&
            sensor.Value >= 0 && !float.IsInfinity(sensor.Value.Value)).Select(sensor => (double?)sensor.Value.Value).FirstOrDefault();
    }

    public void Dispose()
    {
        computer.Close();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
            TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
