using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DesktopPanel;

internal sealed class ExtensionCard(ExtensionManifest manifest, Preferences preferences, Action save)
    : PanelCard(manifest.CardId, manifest.Name)
{
    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        body.Children.Add(Ui.Text(manifest.Name, 16, true));
        if (manifest.Text is { } text)
            body.Children.Add(Ui.Note(text));

        foreach (var step in manifest.Checklist ?? [])
        {
            bool isChecked = preferences.ExtensionChecklist.TryGetValue(manifest.Id, out var completed) &&
                completed.Contains(step.Id);
            var item = new CheckBox { Content = Ui.Note(step.Label), IsChecked = isChecked };
            AutomationProperties.SetName(item, step.Label);
            item.Checked += (_, _) => SetChecked(step.Id, true);
            item.Unchecked += (_, _) => SetChecked(step.Id, false);
            body.Children.Add(item);
        }

        var status = Ui.Note("");
        foreach (var link in manifest.Links ?? [])
        {
            Ui.Gap(body, 5);
            body.Children.Add(Ui.Button(link.Label, () =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(new Uri(link.Url).AbsoluteUri) { UseShellExecute = true })?.Dispose();
                    status.Text = "";
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException)
                {
                    status.Text = "无法打开链接。";
                }
            }));
        }

        body.Children.Add(status);
        return Ui.Box(body);
    }

    private void SetChecked(string step, bool selected)
    {
        if (!preferences.ExtensionChecklist.TryGetValue(manifest.Id, out var completed))
            preferences.ExtensionChecklist[manifest.Id] = completed = new(StringComparer.Ordinal);
        if (selected)
            completed.Add(step);
        else
            completed.Remove(step);
        save();
    }
}
