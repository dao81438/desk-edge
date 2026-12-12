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

    private ThemeDefinition Resolve(string? id) =>
        id is not null && themes.TryGetValue(id, out var selected) ? selected : themes["dark"];

    public (string Color, double Opacity) Layer(Preferences preferences, AppearanceLayer layer)
    {
        var theme = Resolve(preferences.Theme);
        var defaults = layer switch
        {
            AppearanceLayer.Background => (theme.Surface, theme.Opacity),
            AppearanceLayer.Cards => (theme.Card, theme.CardOpacity),
            _ => ("#596961", 0.85),
        };
        var appearance = preferences.GetAppearance(layer);
        return (appearance?.Color ?? defaults.Item1,
            appearance?.Opacity ?? Math.Clamp(defaults.Item2, 0, 1));
    }

    public void Apply(Preferences preferences)
    {
        var theme = Resolve(preferences.Theme);
        var background = Layer(preferences, AppearanceLayer.Background);
        var cards = Layer(preferences, AppearanceLayer.Cards);
        var marker = Layer(preferences, AppearanceLayer.EdgeMarker);
        var resources = Application.Current.Resources;
        resources["Surface"] = Brush(background.Color, background.Opacity);
        resources["SettingsSurface"] = Brush(theme.Surface);
        resources["Card"] = Brush(cards.Color, cards.Opacity);
        resources["EdgeMarker"] = Brush(marker.Color, marker.Opacity);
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
