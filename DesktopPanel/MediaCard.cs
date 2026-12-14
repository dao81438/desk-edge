using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Management.Deployment;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace DesktopPanel;

internal sealed class MediaCard(PreferencesStore store, Action showPlayers) : PanelCard("media", "媒体控制")
{
    private sealed record View(Button Source, TextBlock Title, TextBlock Artist, TextBlock State, Image Art, FrameworkElement Placeholder,
        Button Previous, Button Play, Button Next, StackPanel? PlayerList);

    private readonly Dictionary<string, string> labels = new(StringComparer.OrdinalIgnoreCase);
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private Session? observedSession;
    private View? view;
    private int refreshQueued;
    private string? artworkKey;
    private BitmapImage? artwork;
    private string? pickerKey;
    private bool changing;
    private bool refreshRequested;
    private bool busy;
    private DateTimeOffset nextManagerAttempt;

    public override int RefreshIntervalMilliseconds(bool detailed) => 10000;

    public override void Suspend()
    {
        view = null;
        ObserveSession(null);
        ObserveManager(null);
    }

    public override void Dispose() => Suspend();

    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        var source = Ui.Button("选择播放器", showPlayers);
        source.MaxWidth = 172;
        var sourceLabel = Ui.Text("选择播放器");
        sourceLabel.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = source });
        source.Content = sourceLabel;
        body.Children.Add(Ui.Split(Ui.ModuleTitle(Id, Title), source));
        Ui.Gap(body, 11);

        var art = new Image { Stretch = Stretch.UniformToFill, Width = 54, Height = 54, Visibility = Visibility.Collapsed };
        art.Clip = new RectangleGeometry(new Rect(0, 0, 54, 54), 11, 11);
        var placeholder = new Grid();
        foreach (var size in new[] { 46, 38, 30 })
        {
            var ring = new System.Windows.Shapes.Ellipse
                { Width = size, Height = size, StrokeThickness = 2, Opacity = 0.25 };
            ring.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
            placeholder.Children.Add(ring);
        }
        var note = PanelIcons.Draw("media");
        note.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Children.Add(note);
        var artStack = new Grid();
        artStack.Children.Add(placeholder);
        artStack.Children.Add(art);
        var artBox = Ui.Box(artStack, false);
        artBox.Padding = new Thickness(0);
        artBox.Width = artBox.Height = 56;
        artBox.Margin = new Thickness(0, 0, 11, 0);

        var song = Ui.Text("暂无媒体", 16, true);
        var artist = Ui.Text("在播放器中开始播放", 12, muted: true);
        var vertical = Ui.Stack();
        vertical.VerticalAlignment = VerticalAlignment.Center;
        vertical.Children.Add(song);
        vertical.Children.Add(artist);
        var track = new DockPanel();
        DockPanel.SetDock(artBox, Dock.Left);
        track.Children.Add(artBox);
        track.Children.Add(vertical);
        body.Children.Add(track);
        Ui.Gap(body, 9);

        var previous = Ui.IconButton("\uE892", "上一首", () => _ = ControlAsync("previous"));
        var play = Ui.IconButton("\uE768", "播放", () => _ = ControlAsync("play"), true);
        play.Width = 62;
        play.Height = 40;
        var next = Ui.IconButton("\uE893", "下一首", () => _ = ControlAsync("next"));
        previous.IsEnabled = play.IsEnabled = next.IsEnabled = false;
        var controls = Ui.Buttons(previous, play, next);
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(controls);
        var status = Ui.Note("");
        status.Visibility = Visibility.Collapsed;
        body.Children.Add(status);

        StackPanel? list = null;
        if (detailed)
        {
            Ui.Gap(body, 15);
            body.Children.Add(Ui.Text("选择播放器", 13, muted: true));
            list = Ui.Stack(5);
            body.Children.Add(list);
        }

        view = new View(source, song, artist, status, art, placeholder, previous, play, next, list);
        pickerKey = null;
        return Ui.Box(body);
    }

    public override async Task RefreshAsync(bool detailed)
    {
        if (view is null)
            return;
        if (busy)
        {
            refreshRequested = true;
            return;
        }

        busy = true;
        var target = view;
        try
        {
            if (manager is null && DateTimeOffset.Now >= nextManagerAttempt)
            {
                nextManagerAttempt = DateTimeOffset.Now.AddSeconds(8);
                var available = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                if (view is not null)
                    ObserveManager(available);
            }
            if (manager is null || !ReferenceEquals(target, view))
                return;

            var sessions = manager.GetSessions();
            var session = SelectSession(sessions);
            ObserveSession(session);
            PopulatePicker(target, sessions);
            if (session is null)
            {
                Reset(target, store.Value.Player is null ? "" : "选定的播放器已关闭，可重新选择或跟随系统。");
                return;
            }

            var info = session.GetPlaybackInfo();
            var properties = await session.TryGetMediaPropertiesAsync();
            if (!ReferenceEquals(view, target))
                return;

            string name = DisplayName(session.SourceAppUserModelId);
            var title = string.IsNullOrWhiteSpace(properties.Title) ? "未提供曲名" : properties.Title;
            if (target.Source.Content is TextBlock label)
                label.Text = name;
            target.Source.ToolTip = name + " · 选择播放器";
            target.Title.Text = title;
            target.Artist.Text = string.IsNullOrWhiteSpace(properties.Artist) ? name : properties.Artist;
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            target.Previous.IsEnabled = info.Controls.IsPreviousEnabled;
            target.Next.IsEnabled = info.Controls.IsNextEnabled;
            target.Play.IsEnabled = info.Controls.IsPlayPauseToggleEnabled ||
                (playing ? info.Controls.IsPauseEnabled : info.Controls.IsPlayEnabled);
            ((TextBlock)target.Play.Content).Text = playing ? "\uE769" : "\uE768";
            string playbackAction = playing ? "暂停" : "播放";
            target.Play.ToolTip = playbackAction;
            AutomationProperties.SetName(target.Play, playbackAction);
            Status(target, "");
            string key = string.Join('\n', session.SourceAppUserModelId, properties.Title, properties.Artist, properties.AlbumTitle,
                properties.Thumbnail is null ? "" : "cover");
            if (artworkKey != key)
            {
                artwork = await ReadArtAsync(properties.Thumbnail);
                artworkKey = key;
            }

            if (ReferenceEquals(view, target))
                SetArt(target, artwork);
        }
        catch (Exception error) when (IsMediaError(error))
        {
            ObserveSession(null);
            ObserveManager(null);
            nextManagerAttempt = DateTimeOffset.Now.AddSeconds(8);
            if (ReferenceEquals(target, view))
                Reset(target, "当前无法读取媒体会话，稍后重试。");
        }
        finally
        {
            busy = false;
            if (refreshRequested)
            {
                refreshRequested = false;
                _ = RefreshAsync(view?.PlayerList is not null);
            }
        }
    }

    private void ObserveManager(GlobalSystemMediaTransportControlsSessionManager? next)
    {
        if (manager is not null)
        {
            manager.CurrentSessionChanged -= ManagerChanged;
            manager.SessionsChanged -= SessionsChanged;
        }
        manager = next;
        if (manager is not null)
        {
            manager.CurrentSessionChanged += ManagerChanged;
            manager.SessionsChanged += SessionsChanged;
        }
        else
        {
            nextManagerAttempt = DateTimeOffset.MinValue;
        }
    }

    private void ObserveSession(Session? next)
    {
        if (Equals(observedSession, next))
            return;
        if (observedSession is not null)
        {
            observedSession.MediaPropertiesChanged -= MediaChanged;
            observedSession.PlaybackInfoChanged -= PlaybackChanged;
        }
        observedSession = next;
        if (observedSession is not null)
        {
            observedSession.MediaPropertiesChanged += MediaChanged;
            observedSession.PlaybackInfoChanged += PlaybackChanged;
        }
    }

    private void ManagerChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => QueueRefresh();
    private void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args) => QueueRefresh();
    private void MediaChanged(Session sender, MediaPropertiesChangedEventArgs args) => QueueRefresh();
    private void PlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args) => QueueRefresh();

    private void QueueRefresh()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || Interlocked.Exchange(ref refreshQueued, 1) != 0)
            return;
        _ = dispatcher.InvokeAsync(() =>
        {
            Interlocked.Exchange(ref refreshQueued, 0);
            if (view is { } target)
                _ = RefreshAsync(target.PlayerList is not null);
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private Session? SelectSession(IReadOnlyList<Session> sessions) =>
        store.Value.Player is { } id
            ? (manager?.GetCurrentSession() is { } current && current.SourceAppUserModelId == id
                ? current : sessions.FirstOrDefault(session => session.SourceAppUserModelId == id))
            : manager?.GetCurrentSession() ?? sessions.FirstOrDefault();

    private async Task ControlAsync(string command)
    {
        if (manager is null || changing)
            return;
        changing = true;
        try
        {
            var session = SelectSession(manager.GetSessions());
            if (session is null)
                return;

            var info = session.GetPlaybackInfo();
            var success = command switch
            {
                "previous" => await session.TrySkipPreviousAsync(),
                "next" => await session.TrySkipNextAsync(),
                _ when info.Controls.IsPlayPauseToggleEnabled => await session.TryTogglePlayPauseAsync(),
                _ when info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => await session.TryPauseAsync(),
                _ => await session.TryPlayAsync(),
            };
            if (success)
                await RefreshAsync(view?.PlayerList is not null);
            else if (view is { } target)
                Status(target, "播放器当前无法执行此操作。");
        }
        catch (Exception error) when (IsMediaError(error))
        {
            if (view is { } target)
                Status(target, "媒体会话已变化，请重试。");
        }
        finally
        {
            changing = false;
        }
    }

    private void PopulatePicker(View target, IReadOnlyList<Session> sessions)
    {
        var list = target.PlayerList;
        if (list is null)
            return;
        string[] ids = sessions.Select(session => session.SourceAppUserModelId).Distinct().ToArray();
        string key = string.Join('\n', ids.Prepend(store.Value.Player ?? ""));
        if (key == pickerKey)
            return;
        pickerKey = key;
        list.Children.Clear();
        AddChoice("跟随系统", null);
        foreach (string id in ids)
            AddChoice(DisplayName(id), id);
        if (ids.Length == 0)
            list.Children.Add(Ui.Note("当前没有播放器向 Windows 提供媒体会话。"));

        void AddChoice(string caption, string? id)
        {
            bool selected = id == store.Value.Player;
            var button = Ui.Button(selected ? caption + "  ✓" : caption, () =>
            {
                store.Value.Player = id;
                bool saved = store.Save();
                PopulatePicker(target, sessions);
                _ = RefreshAsync(true);
                if (!saved)
                    Status(target, "无法保存播放器选择。");
            }, selected);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 0, 0, 5);
            list.Children.Add(button);
        }
    }

    private string DisplayName(string id)
    {
        if (labels.TryGetValue(id, out string? label))
            return label;
        string name = id;
        try
        {
            int separator = id.IndexOf('!');
            if (separator > 0)
            {
                string family = id[..separator];
                var userPackages = new PackageManager().FindPackagesForUser(string.Empty, family);
                name = userPackages.FirstOrDefault()?.DisplayName ?? family.Split('_')[0];
            }
            else
            {
                name = Path.GetFileNameWithoutExtension(id);
                if (id.Contains("moekoe", StringComparison.OrdinalIgnoreCase))
                    name = "MoeKoe Music";
            }
        }
        catch (Exception error) when (IsMediaError(error)) { }
        labels[id] = string.IsNullOrWhiteSpace(name) ? "播放器" : name;
        return labels[id];
    }

    private static async Task<BitmapImage?> ReadArtAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null)
            return null;
        try
        {
            using var input = await reference.OpenReadAsync();
            if (input.Size > 12_000_000)
                return null;
            using var source = input.AsStreamForRead();
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 112;
            bitmap.StreamSource = source;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception error) when (IsMediaError(error) || error is FormatException or NotSupportedException)
        {
            return null;
        }
    }

    private static void SetArt(View target, BitmapImage? image)
    {
        target.Art.Source = image;
        target.Art.Visibility = image is null ? Visibility.Collapsed : Visibility.Visible;
        target.Placeholder.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Reset(View target, string message)
    {
        if (target.Source.Content is TextBlock label)
            label.Text = "选择播放器";
        target.Title.Text = "暂无媒体";
        target.Artist.Text = "在播放器中开始播放";
        target.Previous.IsEnabled = target.Play.IsEnabled = target.Next.IsEnabled = false;
        SetArt(target, null);
        Status(target, message);
    }

    private static void Status(View target, string message)
    {
        target.State.Text = message;
        target.State.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static bool IsMediaError(Exception error) => error is COMException or IOException or
        InvalidOperationException or UnauthorizedAccessException or ArgumentException;
}
