using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace DesktopPanel;

internal sealed class AudioCard(Action showMixer) : PanelCard("audio", "系统音量")
{
    private sealed record Level(string Id, string Name, float Volume, bool Muted, bool Mixed = false);
    private sealed record Output(string Id, string Name, Level Master, IReadOnlyList<Level> Apps);
    private readonly record struct Identity(string Key, string Name);
    private readonly record struct Change(string Device, string App, float? Volume);

    private sealed class VolumeRow
    {
        public TextBlock? Name { get; init; }
        public required TextBlock Value { get; init; }
        public required Slider Slider { get; init; }
        public required Button Mute { get; init; }
        public bool Updating { get; set; }
        public bool? LastMuted { get; set; }
    }

    private readonly Dictionary<string, VolumeRow> appRows = new(StringComparer.OrdinalIgnoreCase);
    private VolumeRow? master;
    private StackPanel? apps;
    private TextBlock? outputText;
    private TextBlock? status;
    private string? outputId;
    private readonly List<Change> pending = [];
    private bool writing;
    private bool reading;
    private bool disposed;
    private long revision;

    public override int RefreshIntervalMilliseconds(bool detailed) => 2000;

    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        outputText = Ui.Text("正在读取输出设备…", 11, muted: true);
        status = Ui.Note("");
        apps = null;
        appRows.Clear();

        if (!detailed)
        {
            body.Children.Add(Ui.Split(Ui.ModuleTitle(Id, Title), Ui.Button("应用混音 ›", showMixer)));
            Ui.Gap(body, 7);
        }

        master = MakeRow(body, "", "主音量", detailed);
        body.Children.Add(outputText);
        if (detailed)
        {
            Ui.Gap(body, 16);
            body.Children.Add(Ui.Text("应用混音", 13, true));
            apps = Ui.Stack(7);
            body.Children.Add(apps);
        }
        body.Children.Add(status);
        status.Visibility = Visibility.Collapsed;
        outputId = null;
        return Ui.Box(body);
    }

    public override async Task RefreshAsync(bool detailed)
    {
        if (master is not { } target || outputText is null || status is null || writing || reading || disposed)
            return;

        reading = true;
        long startedAt = revision;
        try
        {
            var state = await Task.Run(() => Read(detailed));
            if (disposed || writing || startedAt != revision || !ReferenceEquals(master, target))
                return;
            outputId = state.Id;
            outputText.Text = state.Name;
            Apply(target, state.Master);
            if (apps is not null)
                SyncApps(state.Apps);
            ShowStatus("");
        }
        catch (Exception error) when (IsAudioError(error))
        {
            if (disposed || startedAt != revision || !ReferenceEquals(master, target))
                return;
            outputId = null;
            outputText.Text = "当前没有可用的音频输出设备";
            target.Slider.IsEnabled = target.Mute.IsEnabled = false;
            if (apps is not null)
                SyncApps([]);
            ShowStatus("连接输出设备后会自动恢复。");
        }
        finally { reading = false; }
    }

    public override void Suspend()
    {
        master = null;
        apps = null;
        appRows.Clear();
        outputId = null;
    }

    public override void Dispose() => disposed = true;

    private void SyncApps(IReadOnlyList<Level> levels)
    {
        if (apps is null)
            return;
        if (!appRows.Keys.SequenceEqual(levels.Select(level => level.Id), StringComparer.OrdinalIgnoreCase))
        {
            // Keep capture while the user adjusts a slider, even if an app opens or closes a session.
            if (apps.IsMouseCaptureWithin)
                return;
            appRows.Clear();
            apps.Children.Clear();
            foreach (var level in levels)
                appRows.Add(level.Id, MakeRow(apps, level.Id, level.Name, true));
        }

        if (levels.Count == 0)
        {
            if (apps.Children.Count == 0)
                apps.Children.Add(Ui.Note("应用发出声音后会显示在这里。"));
            return;
        }

        foreach (var level in levels)
            if (appRows.TryGetValue(level.Id, out var row))
                Apply(row, level);
    }

    private VolumeRow MakeRow(Panel host, string id, string label, bool showName)
    {
        var segment = Ui.Stack(3);
        var name = showName ? Ui.Text(label, 13, true) : null;
        if (name is not null)
            segment.Children.Add(name);
        var value = Ui.Text("—", 12, muted: true);
        value.Width = 37;
        value.TextAlignment = TextAlignment.Right;
        var slider = new Slider { Margin = new Thickness(0, 0, 5, 0), IsEnabled = false };
        AutomationProperties.SetName(slider, label + "音量");
        var mute = Ui.IconButton("\uE767", label + "静音", () => Adjust(id, null));
        mute.IsEnabled = false;
        segment.Children.Add(Ui.Split(slider, Ui.Buttons(value, mute)));
        host.Children.Add(segment);
        var row = new VolumeRow { Name = name, Value = value, Slider = slider, Mute = mute };
        slider.ValueChanged += (_, args) =>
        {
            if (row.Updating || !slider.IsEnabled)
                return;
            row.Value.Text = $"{Math.Round(args.NewValue)}%";
            Adjust(id, (float)args.NewValue / 100);
        };
        Ui.Gap(host, 5);
        return row;
    }

    private static void Apply(VolumeRow row, Level level)
    {
        row.Updating = true;
        row.Slider.IsEnabled = row.Mute.IsEnabled = true;
        if (row.Name is not null)
            row.Name.Text = level.Mixed ? level.Name + " · 部分静音" : level.Name;
        if (!row.Slider.IsMouseCaptureWithin)
        {
            row.Slider.Value = Math.Round(level.Volume * 100);
            row.Value.Text = $"{row.Slider.Value}%";
        }
        if (row.LastMuted != level.Muted)
        {
            if (row.Mute.Content is TextBlock icon)
                icon.Text = level.Muted ? "\uE74F" : "\uE767";
            AutomationProperties.SetName(row.Mute, level.Name + (level.Muted ? "取消静音" : "静音"));
            row.Mute.ToolTip = level.Muted ? "取消静音" : "静音";
            Ui.SetButtonTheme(row.Mute, level.Muted);
            row.LastMuted = level.Muted;
        }
        row.Updating = false;
    }

    private void Adjust(string id, float? volume)
    {
        if (outputId is null || disposed)
            return;
        revision++;
        // Dragging a slider generates more updates than Core Audio needs. Keep the most recent value.
        if (volume is not null)
            pending.RemoveAll(change => change.Device == outputId && change.App == id && change.Volume is not null);
        pending.Add(new Change(outputId, id, volume));
        if (!writing)
            _ = SendChangesAsync();
    }

    private async Task SendChangesAsync()
    {
        writing = true;
        try
        {
            while (pending.Count > 0 && !disposed)
            {
                await Task.Delay(45);
                if (disposed)
                    return;
                var batch = pending.ToArray();
                pending.Clear();
                await Task.Run(() => Write(batch));
            }
        }
        catch (Exception error) when (IsAudioError(error))
        {
            pending.Clear();
            if (!disposed)
                ShowStatus("音频会话已变化，请重试。");
        }
        finally { writing = false; }
        if (!disposed)
            await RefreshAsync(apps is not null);
    }

    private static void Write(Change[] changes)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        string deviceId = device.ID;
        foreach (var change in changes.Where(change => change.Device == deviceId))
        {
            if (change.App.Length != 0)
            {
                UpdateApp(device, change.App, change.Volume);
                continue;
            }

            var endpoint = device.AudioEndpointVolume;
            if (change.Volume is { } value)
                endpoint.MasterVolumeLevelScalar = value;
            else
                endpoint.Mute = !endpoint.Mute;
        }
    }

    private void ShowStatus(string message)
    {
        if (status is null)
            return;
        status.Text = message;
        status.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static Output Read(bool detailed)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var endpoint = device.AudioEndpointVolume;
        var master = new Level("", "主音量", endpoint.MasterVolumeLevelScalar, endpoint.Mute);
        if (!detailed)
            return new Output(device.ID, device.FriendlyName, master, Array.Empty<Level>());

        var levels = new List<Level>();
        VisitSessions(device, (session, identity) =>
        {
            var simpleVolume = session.SimpleAudioVolume;
            levels.Add(new Level(identity.Key, identity.Name, simpleVolume.Volume, simpleVolume.Mute));
        });
        var applications = levels.GroupBy(level => level.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var first = group.First();
                bool allMuted = group.All(level => level.Muted);
                return first with
                {
                    Volume = group.Max(level => level.Volume), Muted = allMuted,
                    Mixed = !allMuted && group.Any(level => level.Muted),
                };
            }).OrderBy(level => level.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(level => level.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        return new Output(device.ID, device.FriendlyName, master, applications);
    }

    private static void UpdateApp(MMDevice device, string id, float? volume)
    {
        bool mute = false;
        if (volume is null)
        {
            VisitSessions(device, (session, identity) =>
            {
                if (string.Equals(identity.Key, id, StringComparison.OrdinalIgnoreCase) && !session.SimpleAudioVolume.Mute)
                    mute = true;
            });
        }

        VisitSessions(device, (session, identity) =>
        {
            if (!string.Equals(identity.Key, id, StringComparison.OrdinalIgnoreCase))
                return;
            if (volume is { } value)
                session.SimpleAudioVolume.Volume = value;
            else
                session.SimpleAudioVolume.Mute = mute;
        });
    }

    private static void VisitSessions(MMDevice device, Action<AudioSessionControl, Identity> visit)
    {
        var names = new Dictionary<uint, Identity>();
        var manager = device.AudioSessionManager;
        var sessions = manager.Sessions;
        for (int i = 0; i < sessions.Count; i++)
        {
            try
            {
                using var session = sessions[i];
                if (session.State == AudioSessionState.AudioSessionStateExpired)
                    continue;

                var identity = new Identity("system", "系统声音");
                if (!session.IsSystemSoundsSession)
                {
                    uint pid = session.GetProcessID;
                    if (!names.TryGetValue(pid, out identity))
                    {
                        identity = Identify(pid, session.DisplayName);
                        names.Add(pid, identity);
                    }
                }
                visit(session, identity);
            }
            catch (Exception error) when (IsAudioError(error)) { /* A process may close its audio session during enumeration. */ }
        }
    }

    private static Identity Identify(uint pid, string displayName)
    {
        if (displayName.StartsWith('@'))
            displayName = "";
        try
        {
            using var process = Process.GetProcessById((int)pid);
            string name = process.ProcessName;
            string key = name;
            try
            {
                var module = process.MainModule;
                if (module is not null)
                {
                    key = module.FileName;
                    if (!string.IsNullOrWhiteSpace(module.FileVersionInfo.FileDescription))
                        name = module.FileVersionInfo.FileDescription;
                }
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
            return new Identity(key, string.IsNullOrWhiteSpace(displayName) ? name : displayName);
        }
        catch (Exception error) when (error is ArgumentException or Win32Exception or InvalidOperationException)
        {
            return new Identity($"pid:{pid}", string.IsNullOrWhiteSpace(displayName) ? $"应用 {pid}" : displayName);
        }
    }

    private static bool IsAudioError(Exception error) => error is COMException or InvalidOperationException or
        ArgumentException or UnauthorizedAccessException or System.IO.FileNotFoundException or InvalidCastException;
}
