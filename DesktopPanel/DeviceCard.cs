using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DesktopPanel;

internal sealed class DeviceCard(Action showDetails) : PanelCard("device", "设备状态")
{
    private sealed record View(TextBlock Cpu, TextBlock Memory, TextBlock? MemoryDetail, TextBlock Battery, TextBlock? Disk);
    private View? view;
    private readonly System.Windows.Media.ScaleTransform cpuFill = new(0, 1);
    private readonly System.Windows.Media.ScaleTransform ramFill = new(0, 1);
    private (ulong Total, ulong Idle)? sample;
    private DateTimeOffset lastSample;
    private DateTimeOffset nextDisk;

    public override void Suspend()
    {
        sample = null;
        lastSample = DateTimeOffset.MinValue;
    }

    public override int RefreshIntervalMilliseconds(bool detailed) => 1000;

    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        var cpu = Ui.Text("—", detailed ? 25 : 14, true);
        var ram = Ui.Text("—", detailed ? 25 : 14, true);
        var battery = Ui.Text("", 12, muted: true);
        battery.Visibility = Visibility.Collapsed;
        if (!detailed)
        {
            body.Children.Add(Ui.Split(Ui.ModuleTitle(Id, Title), Ui.Button("详情 ›", showDetails)));
            Ui.Gap(body, 8);
            cpuFill.ScaleX = ramFill.ScaleX = 0;
            body.Children.Add(Meter("CPU", cpu, cpuFill));
            body.Children.Add(Meter("内存", ram, ramFill));
            body.Children.Add(battery);
            view = new View(cpu, ram, null, battery, null);
        }
        else
        {
            var memoryDetail = Ui.Text("—", 11, muted: true);
            var disk = Ui.Text("—", 12, muted: true);
            var metrics = new Grid();
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            var first = Metric("CPU", cpu, Ui.Text("当前占用", 11, muted: true));
            first.Margin = new Thickness(0, 0, 5, 0);
            var second = Metric("内存", ram, memoryDetail);
            second.Margin = new Thickness(5, 0, 0, 0);
            Grid.SetColumn(second, 1);
            metrics.Children.Add(first);
            metrics.Children.Add(second);
            body.Children.Add(metrics);
            Ui.Gap(body, 12);
            var storage = Ui.Stack();
            storage.Children.Add(Ui.Text("系统盘", 14, true));
            storage.Children.Add(disk);
            body.Children.Add(Ui.Box(storage));
            body.Children.Add(battery);
            view = new View(cpu, ram, memoryDetail, battery, disk);
            nextDisk = DateTimeOffset.MinValue;
        }

        lastSample = DateTimeOffset.MinValue;
        return Ui.Box(body);
    }

    public override Task RefreshAsync(bool detailed)
    {
        if (view is null || DateTimeOffset.Now - lastSample < TimeSpan.FromMilliseconds(900))
            return Task.CompletedTask;

        lastSample = DateTimeOffset.Now;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong total = kernel.Value + user.Value;
            if (sample is { } previous && total > previous.Total && idle.Value >= previous.Idle)
            {
                double usage = 1 - (idle.Value - previous.Idle) / (double)(total - previous.Total);
                cpuFill.ScaleX = Math.Clamp(usage, 0, 1);
                view.Cpu.Text = Math.Round(100 * cpuFill.ScaleX) + "%";
            }
            sample = (total, idle.Value);
        }
        else
        {
            cpuFill.ScaleX = 0;
            view.Cpu.Text = "—";
            sample = null;
        }

        var state = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref state))
        {
            ramFill.ScaleX = state.Load / 100.0;
            view.Memory.Text = state.Load + "%";
            if (view.MemoryDetail is not null)
                view.MemoryDetail.Text = $"{Gib(state.TotalPhysical - state.AvailablePhysical)} / {Gib(state.TotalPhysical)} GB";
        }
        else
        {
            ramFill.ScaleX = 0;
            view.Memory.Text = "—";
            if (view.MemoryDetail is not null)
                view.MemoryDetail.Text = "无法读取";
        }

        if (GetSystemPowerStatus(out var power) && (power.BatteryFlags & 128) == 0 && power.Percent <= 100)
        {
            view.Battery.Text = $"电池 {power.Percent}%" + ((power.BatteryFlags & 8) != 0 ? " · 正在充电" :
                power.AcLineStatus == 1 ? " · 已接通电源" : "");
            view.Battery.Visibility = Visibility.Visible;
        }
        else
            view.Battery.Visibility = Visibility.Collapsed;

        if (view.Disk is not null && DateTimeOffset.Now >= nextDisk)
        {
            nextDisk = DateTimeOffset.Now.AddSeconds(15);
            view.Disk.Text = DiskStatus();
        }
        return Task.CompletedTask;
    }

    private static FrameworkElement Meter(string title, TextBlock value, System.Windows.Media.ScaleTransform fill)
    {
        var label = Ui.Text(title, 13, muted: true);
        label.Width = 56;
        value.Width = 75;
        value.TextAlignment = TextAlignment.Right;
        var level = new Border { CornerRadius = new CornerRadius(4), RenderTransform = fill };
        level.SetResourceReference(Border.BackgroundProperty, "Accent");
        var track = new Border { CornerRadius = new CornerRadius(4), Height = 7, Child = level };
        track.SetResourceReference(Border.BackgroundProperty, "SettingsTrack");
        var row = new DockPanel { MinHeight = 32 };
        row.Children.Add(label);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        row.Children.Add(track);
        return row;
    }

    private static Border Metric(string name, TextBlock value, TextBlock note)
    {
        var column = Ui.Stack();
        column.Children.Add(Ui.Text(name, 12, muted: true));
        Ui.Gap(column, 4);
        column.Children.Add(value);
        column.Children.Add(note);
        return Ui.Box(column, false);
    }

    private static string DiskStatus()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            return $"{drive.Name}   剩余 {Gib((ulong)drive.AvailableFreeSpace)} / {Gib((ulong)drive.TotalSize)} GB";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return "无法读取系统盘";
        }
    }

    private static string Gib(ulong bytes) => (bytes / 1_073_741_824.0).ToString("0.#");

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low, High;
        public readonly ulong Value => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, ExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLineStatus, BatteryFlags, Percent, SystemStatus;
        public uint BatteryLife, BatteryFullLife;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
}
