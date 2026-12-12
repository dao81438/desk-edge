using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Windows.Devices.Radios;

namespace DesktopPanel;

internal sealed class ConnectionCard(Action showDetails) : PanelCard("connections", "连接管理")
{
    private sealed record View(TextBlock Summary, StackPanel? Networks, TextBlock? Status, Button? WifiToggle, Button? BluetoothToggle, Button? Scan);

    private View? view;
    private IReadOnlyList<Radio> radios = [];
    private DateTimeOffset lastRefresh;
    private DateTimeOffset listRefresh;
    private string? listKey;
    private bool refreshing;
    private bool acting;
    private bool scanRequested;
    private Wifi.Network? connectingTo;
    private DateTimeOffset connectionDeadline;

    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        var summary = Ui.Text("正在读取网络…", 12, muted: true);
        listKey = null;
        lastRefresh = DateTimeOffset.MinValue;
        listRefresh = DateTimeOffset.MinValue;

        if (!detailed)
        {
            summary.MaxWidth = 143;
            var open = Ui.Button("连接详情", showDetails);
            open.Content = Ui.Buttons(summary, Ui.Icon("\uE76C", 11));
            open.ToolTip = "连接详情";
            body.Children.Add(Ui.Split(Ui.Text(Title, 15, true), open));
            view = new View(summary, null, null, null, null, null);
            return Ui.Box(body);
        }

        var wireless = Ui.Stack();
        var heading = Ui.Stack();
        heading.Children.Add(Ui.Text("Wi-Fi", 14, true));
        heading.Children.Add(summary);
        var wifiToggle = Ui.Button("Wi-Fi 设置", () => _ = ToggleAsync(RadioKind.WiFi));
        wireless.Children.Add(Ui.Split(heading, wifiToggle));
        Ui.Gap(wireless, 10);
        var scan = Ui.Button("刷新网络", () => _ = ScanAsync());
        wireless.Children.Add(Ui.Split(Ui.Text("可用网络", 12, muted: true), scan));
        var networks = Ui.Stack(6);
        wireless.Children.Add(networks);
        wireless.Children.Add(SettingsButton("Windows 网络设置 ›", "network-wifi"));
        body.Children.Add(Ui.Box(wireless));

        var bluetooth = Ui.Stack();
        var bluetoothToggle = Ui.Button("蓝牙设置", () => _ = ToggleAsync(RadioKind.Bluetooth));
        bluetooth.Children.Add(Ui.Split(Ui.Text("蓝牙", 14, true), bluetoothToggle));
        Ui.Gap(bluetooth);
        bluetooth.Children.Add(SettingsButton("管理和配对设备 ›", "bluetooth"));
        body.Children.Add(Ui.Box(bluetooth));

        var other = Ui.Stack();
        other.Children.Add(Ui.Split(Ui.Text("VPN", 14, true), SettingsButton("设置 ›", "network-vpn")));
        Ui.Gap(other, 5);
        other.Children.Add(Ui.Split(Ui.Text("飞行模式", 14, true), SettingsButton("设置 ›", "network-airplanemode")));
        body.Children.Add(Ui.Box(other));
        var status = Ui.Note("");
        status.Visibility = Visibility.Collapsed;
        body.Children.Add(status);
        view = new View(summary, networks, status, wifiToggle, bluetoothToggle, scan);
        return body;
    }

    public override async Task RefreshAsync(bool detailed)
    {
        if (view is null || refreshing || DateTimeOffset.Now - lastRefresh < TimeSpan.FromSeconds(detailed ? 3 : 6))
            return;

        refreshing = true;
        lastRefresh = DateTimeOffset.Now;
        var target = view;
        try
        {
            bool triggerScan = detailed && scanRequested;
            scanRequested = false;
            if (triggerScan)
            {
                await Task.Run(() => Wifi.Read(false, true));
                await Task.Delay(1100);
            }
            var snapshot = await Task.Run(() => Wifi.Read(detailed, false));
            if (!ReferenceEquals(view, target))
                return;
            target.Summary.Text = snapshot.Name ?? (snapshot.Connected ? "已连接" : snapshot.Adapter ? "未连接" : "Wi-Fi 不可用");

            if (!detailed)
                return;

            if (DateTimeOffset.Now >= listRefresh || triggerScan)
            {
                listRefresh = DateTimeOffset.Now.AddSeconds(9);
                try { radios = await Radio.GetRadiosAsync(); }
                catch (Exception error) when (IsRadioError(error)) { radios = []; }
            }

            if (!ReferenceEquals(view, target))
                return;
            UpdateToggle(target.WifiToggle!, RadioKind.WiFi, "Wi-Fi");
            UpdateToggle(target.BluetoothToggle!, RadioKind.Bluetooth, "蓝牙");
            target.Scan!.IsEnabled = snapshot.Adapter;
            PopulateNetworks(target.Networks!, snapshot);
            if (connectingTo is { } pending)
            {
                if (snapshot.Networks.Any(network => network.Current && network.Name == pending.Name))
                {
                    connectingTo = null;
                    Status("已连接 " + pending.Name);
                }
                else if (DateTimeOffset.Now > connectionDeadline)
                {
                    connectingTo = null;
                    Status("未能确认连接，请在 Windows 网络设置中查看。");
                }
            }
        }
        catch (Exception error) when (IsRadioError(error))
        {
            if (!ReferenceEquals(view, target))
                return;
            target.Summary.Text = "无法读取网络状态";
            Status("可以通过 Windows 设置管理连接。");
        }
        finally
        {
            refreshing = false;
            if (scanRequested && view?.Networks is not null)
            {
                lastRefresh = DateTimeOffset.MinValue;
                _ = RefreshAsync(true);
            }
        }
    }

    private void PopulateNetworks(StackPanel container, Wifi.Snapshot snapshot)
    {
        string key = snapshot.Error == 0
            ? string.Join('|', snapshot.Networks.Select(network => $"{network.Interface},{network.Name},{network.Profile},{network.Current},{network.Connectable},{Bars(network.Quality)}"))
            : $"error:{snapshot.Error}";
        if (listKey == key)
            return;
        listKey = key;
        container.Children.Clear();

        if (snapshot.Error != 0)
        {
            container.Children.Add(Ui.Note(snapshot.Error == 5 ? "查看网络需要 Windows 位置或网络访问权限。" : "当前无法读取网络列表。"));
            return;
        }
        if (snapshot.Networks.Count == 0)
        {
            container.Children.Add(Ui.Note("没有可显示的网络。"));
            return;
        }

        foreach (var network in snapshot.Networks)
        {
            string signal = Bars(network.Quality) switch { 3 => "信号强", 2 => "信号中等", _ => "信号弱" };
            var label = Ui.NameAndDetail(network.Name, signal + (network.Secure ? " · 加密" : " · 开放"));
            label.ToolTip = network.Name;
            Button action;
            if (network.Current)
            {
                action = Ui.Button("已连接", () => { });
                action.IsEnabled = false;
            }
            else if (network.Profile.Length > 0 && network.Connectable)
                action = Ui.Button("连接", () => _ = ConnectAsync(network));
            else
                action = SettingsButton("系统设置 ›", "network-wifi");

            var row = Ui.Split(label, action);
            row.Margin = new Thickness(0, 0, 0, 5);
            container.Children.Add(row);
        }
    }

    private async Task ScanAsync()
    {
        scanRequested = true;
        lastRefresh = DateTimeOffset.MinValue;
        await RefreshAsync(true);
    }

    private async Task ConnectAsync(Wifi.Network network)
    {
        if (acting)
            return;
        acting = true;
        try
        {
            Status("正在连接 " + network.Name + "…");
            uint result = await Task.Run(() => Wifi.Connect(network));
            if (result != 0)
            {
                Status("无法发起连接，请使用 Windows 网络设置。");
                return;
            }
            connectingTo = network;
            connectionDeadline = DateTimeOffset.Now.AddSeconds(20);
            lastRefresh = DateTimeOffset.MinValue;
            if (view?.Networks is not null)
                await RefreshAsync(true);
        }
        catch (Exception error) when (IsRadioError(error))
        {
            Status("无法发起连接，请使用 Windows 网络设置。");
        }
        finally { acting = false; }
    }

    private void UpdateToggle(Button button, RadioKind kind, string caption)
    {
        var states = radios.Where(radio => radio.Kind == kind).Select(radio => radio.State).ToArray();
        bool enabled = states.Contains(RadioState.On);
        bool available = states.Any(state => state is RadioState.On or RadioState.Off);
        string action = available ? enabled ? "关闭" : "开启" : "系统设置 ›";
        if (button.Content is not TextBlock label || label.Text != action)
            Ui.SetCaption(button, action);
        button.ToolTip = action + " " + caption;
        System.Windows.Automation.AutomationProperties.SetName(button, action + " " + caption);
        Ui.SetButtonTheme(button, enabled);
    }

    private async Task ToggleAsync(RadioKind kind)
    {
        if (acting)
            return;
        string route = kind == RadioKind.WiFi ? "network-wifi" : "bluetooth";
        var devices = radios.Where(radio => radio.Kind == kind && radio.State is RadioState.On or RadioState.Off).ToArray();
        if (devices.Length == 0)
        {
            OpenSettings(route);
            return;
        }

        acting = true;
        try
        {
            var result = await Radio.RequestAccessAsync();
            if (result != RadioAccessStatus.Allowed)
            {
                OpenSettings(route);
                return;
            }
            var desired = devices.Any(radio => radio.State == RadioState.On) ? RadioState.Off : RadioState.On;
            foreach (var radio in devices.Where(radio => radio.State != desired))
            {
                if (await radio.SetStateAsync(desired) != RadioAccessStatus.Allowed)
                {
                    OpenSettings(route);
                    return;
                }
            }
            lastRefresh = DateTimeOffset.MinValue;
            if (view?.Networks is not null)
                await RefreshAsync(true);
        }
        catch (Exception error) when (IsRadioError(error)) { OpenSettings(route); }
        finally { acting = false; }
    }

    private Button SettingsButton(string caption, string uri) => Ui.Button(caption, () => OpenSettings(uri));

    private void OpenSettings(string uri)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:" + uri) { UseShellExecute = true }); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Status("无法打开 Windows 设置。");
        }
    }

    private void Status(string message)
    {
        if (view?.Status is not { } text)
            return;
        text.Text = message;
        text.Visibility = Visibility.Visible;
    }

    private static int Bars(uint strength) => strength >= 68 ? 3 : strength >= 35 ? 2 : 1;
    private static bool IsRadioError(Exception error) => error is COMException or UnauthorizedAccessException or
        InvalidOperationException or ArgumentException or ExternalException;
}
