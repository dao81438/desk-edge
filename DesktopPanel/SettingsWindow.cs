using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopPanel;

internal sealed class SettingsWindow : Window
{
    private readonly PanelWindow panel;
    private readonly PreferencesStore store;
    private readonly ThemeCatalog themes;
    private readonly StackPanel cardRows;
    private readonly StackPanel themeRows;
    private readonly TextBlock status;
    private readonly CheckBox snap;
    private readonly CheckBox locked;
    private readonly CheckBox pinned;
    private bool syncing;

    public SettingsWindow(PanelWindow panel, PreferencesStore store, ThemeCatalog themes)
    {
        this.panel = panel;
        this.store = store;
        this.themes = themes;
        Title = "面板设置";
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        Owner = panel;
        ShowInTaskbar = false;
        Width = 438;
        Height = 615;
        MinWidth = 380;
        MinHeight = 410;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) => NativeWindow.Configure(new WindowInteropHelper(this).Handle, false);
        SetResourceReference(BackgroundProperty, "SettingsSurface");

        var body = Ui.Stack();
        body.Margin = new Thickness(18, 14, 18, 14);
        body.Children.Add(Ui.Text("主题", 17, true));
        Ui.Gap(body);
        themeRows = Ui.Stack();
        body.Children.Add(themeRows);
        body.Children.Add(Ui.Buttons(Ui.Button("打开主题文件夹", OpenThemes), Ui.Button("重新加载主题", ReloadThemes)));
        Ui.Gap(body, 18);

        body.Children.Add(Ui.Text("窗口", 17, true));
        Ui.Gap(body);
        var general = Ui.Stack();
        snap = AddToggle(general, "贴边吸附", UpdateWindow);
        locked = AddToggle(general, "锁定位置", UpdateWindow);
        pinned = AddToggle(general, "始终置顶", UpdateWindow);
        body.Children.Add(Ui.Box(general));

        body.Children.Add(Ui.Text("卡片", 17, true));
        Ui.Gap(body);
        cardRows = Ui.Stack();
        body.Children.Add(cardRows);
        status = Ui.Note("");
        body.Children.Add(status);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        SyncWindowOptions();
        RenderThemes();
        RenderCards();
    }

    public void SyncWindowOptions()
    {
        syncing = true;
        snap.IsChecked = store.Value.Snap;
        locked.IsChecked = store.Value.Locked;
        pinned.IsChecked = store.Value.Pinned;
        syncing = false;
    }

    private void UpdateWindow()
    {
        if (!syncing)
            panel.UpdateWindow(snap.IsChecked == true, locked.IsChecked == true, pinned.IsChecked == true);
    }

    private void RenderThemes()
    {
        themeRows.Children.Clear();
        var choices = themes.Choices.ToArray();
        string current = choices.Any(choice => choice.Key == store.Value.Theme) ? store.Value.Theme : "dark";
        var defaults = Ui.Buttons();
        defaults.Margin = new Thickness(0, 0, 0, 8);
        foreach (var choice in choices)
        {
            bool active = current == choice.Key;
            var option = Ui.Button(choice.Name + (active ? "  ✓" : ""), () =>
            {
                panel.SelectTheme(choice.Key);
                RenderThemes();
            }, active);
            if (choice.Key is "dark" or "light")
            {
                if (defaults.Children.Count > 0)
                    option.Margin = new Thickness(7, 0, 0, 0);
                defaults.Children.Add(option);
            }
            else
            {
                option.Margin = new Thickness(0, 0, 0, 7);
                option.HorizontalContentAlignment = HorizontalAlignment.Left;
                themeRows.Children.Add(option);
            }
        }
        themeRows.Children.Insert(0, defaults);
    }

    private void ReloadThemes()
    {
        themes.Reload();
        if (!themes.Choices.Any(choice => choice.Key == store.Value.Theme))
            panel.SelectTheme("dark");
        else
            themes.Apply(store.Value.Theme);
        RenderThemes();
        status.Text = "主题已重新加载。";
    }

    private void OpenThemes()
    {
        try
        {
            System.IO.Directory.CreateDirectory(ThemeCatalog.Folder);
            Process.Start(new ProcessStartInfo(ThemeCatalog.Folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException or System.IO.IOException)
        {
            status.Text = "无法打开主题文件夹。";
        }
    }

    private void RenderCards()
    {
        cardRows.Children.Clear();
        var cards = panel.OrderedCards.ToArray();
        for (int index = 0; index < cards.Length; index++)
        {
            var card = cards[index];
            var visible = Toggle(card.Title);
            visible.IsChecked = !store.Value.HiddenCards.Contains(card.Id);
            visible.Checked += (_, _) => panel.SetCardVisible(card.Id, true);
            visible.Unchecked += (_, _) => panel.SetCardVisible(card.Id, false);
            var up = Ui.IconButton("\uE70E", $"上移{card.Title}", () => Reorder(card.Id, -1));
            up.IsEnabled = index > 0;
            var down = Ui.IconButton("\uE70D", $"下移{card.Title}", () => Reorder(card.Id, 1));
            down.IsEnabled = index < cards.Length - 1;
            var row = Ui.Split(visible, Ui.Buttons(up, down));
            cardRows.Children.Add(Ui.Box(row));
        }
    }

    private void Reorder(string id, int direction)
    {
        panel.MoveCard(id, direction);
        RenderCards();
    }

    private static CheckBox AddToggle(Panel parent, string title, Action update)
    {
        var item = Toggle(title);
        item.Checked += (_, _) => update();
        item.Unchecked += (_, _) => update();
        parent.Children.Add(item);
        return item;
    }

    private static CheckBox Toggle(string title)
    {
        var item = new CheckBox { Content = title, MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
        item.SetResourceReference(ForegroundProperty, "Ink");
        AutomationProperties.SetName(item, title);
        return item;
    }
}
