using System;
using System.Threading;
using System.Windows;

namespace DesktopPanel;

public partial class App : Application
{
    private Mutex? instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true, @"Local\DesktopPanel.App", out bool first);
        if (!first)
        {
            instance.Dispose();
            instance = null;
            Shutdown();
            return;
        }

        var store = new PreferencesStore();
        var themes = new ThemeCatalog();
        themes.Apply(store.Value.Theme);
        var panel = new PanelWindow(store, themes);
        MainWindow = panel;
        panel.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
