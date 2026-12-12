using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace DesktopPanel;

internal sealed class ThemeCatalog
{
    public static string Folder { get; } = Path.Combine(PreferencesStore.Root, "themes");
    private readonly Dictionary<string, ThemeDefinition> themes = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<(string Key, string Name)> Choices => themes.Select(pair => (pair.Key, pair.Value.Name));

    public ThemeCatalog() => Reload();

    public void Reload()
    {
        themes.Clear();
        var assembly = Assembly.GetExecutingAssembly();
        foreach (string id in new[] { "dark", "light" })
        {
            using var stream = assembly.GetManifestResourceStream($"DesktopPanel.Themes.{id}.json")!;
            themes.Add(id, JsonSerializer.Deserialize<ThemeDefinition>(stream)!);
        }

        try
        {
            Directory.CreateDirectory(Folder);
            foreach (string file in Directory.EnumerateFiles(Folder, "*.json").OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (new FileInfo(file).Length > 64_000)
                        continue;
                    var theme = JsonSerializer.Deserialize<ThemeDefinition>(File.ReadAllText(file));
                    if (theme?.IsValid() == true)
                        themes.TryAdd("file:" + Path.GetFileNameWithoutExtension(file), theme);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public void Apply(string? id)
    {
        var theme = id is not null && themes.TryGetValue(id, out var selected) ? selected : themes["dark"];
        var resources = Application.Current.Resources;
        resources["Surface"] = Brush(theme.Surface, Math.Clamp(theme.Opacity, 0.2, 1));
        resources["SettingsSurface"] = Brush(theme.Surface);
        resources["Card"] = Brush(theme.Card, Math.Clamp(theme.CardOpacity, 0, 1));
        resources["Border"] = Brush(theme.Border);
        resources["Ink"] = Brush(theme.Text);
        resources["Muted"] = Brush(theme.Muted);
        resources["Accent"] = Brush(theme.Accent);
        resources["AccentInk"] = Brush(theme.AccentText);
        resources["Radius"] = new CornerRadius(Math.Clamp(theme.Radius, 0, 30));
        resources["Spacing"] = new Thickness(0, 0, 0, Math.Clamp(theme.Spacing, 4, 22));
    }

    private static SolidColorBrush Brush(string value, double opacity = 1)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }
}
