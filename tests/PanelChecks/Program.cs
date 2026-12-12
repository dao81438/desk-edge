using System.Runtime.InteropServices;
using System.Text.Json;
using DesktopPanel;

var work = Frame(-1920, 0, 0, 1040);
var monitor = new NativeWindow.Screen(0, "secondary", work, false, 1.5);
Equal((-350, 65), Positioning.Locate(new Placement("secondary"), work, 350, 500), "right dock on a negative-coordinate screen");
Equal((-40, 115), Positioning.Locate(new Placement("secondary"), work, 40, 80), "collapsed handle stays inside work area");
Equal((-1920, 270), Positioning.Locate(new Placement("secondary", Edge.Left, 1, 0.5), work, 350, 500), "left dock");
Equal((-1135, 0), Positioning.Locate(new Placement("secondary", Edge.Top, 0.5, 1), work, 350, 500), "top dock");
Equal((-1135, 540), Positioning.Locate(new Placement("secondary", Edge.Bottom, 0.5, 0), work, 350, 500), "bottom dock");
Equal((-1920, 0), Positioning.Locate(new Placement("secondary"), work, 2200, 1200), "oversized panel stays in work area");

var nearRight = Frame(-385, 220, -35, 720);
Equal(Edge.Right, Positioning.Capture(monitor, nearRight, true, false).Edge, "snap threshold follows display scaling");
Equal(Edge.Floating, Positioning.Capture(monitor, nearRight, false, false).Edge, "snap can be disabled");
Equal(Edge.Right, Positioning.Capture(monitor, nearRight, false, true).Edge, "collapse forces closest edge");
Equal(Edge.Right, Positioning.Capture(monitor, Frame(-110, 220, 240, 720), true, false).Edge, "dropping across the screen edge snaps back");
Equal(Edge.Floating, Positioning.Capture(monitor, Frame(-1000, 220, -650, 720), true, false).Edge, "dragging away restores floating");
Equal(new Placement("", Edge.Right, 1, 0), new Placement(null!, (Edge)42, double.NaN, -0.5).Normalized(), "normalize malformed position");

var temp = Path.Combine(Path.GetTempPath(), "desktop-panel-checks-" + Guid.NewGuid());
try
{
    var store = new PreferencesStore(temp);
    Equal("dark", store.Value.Theme, "default theme");
    Equal(true, store.Value.HiddenCards.SetEquals(["device"]), "default cards");
    store.Value.Theme = "light";
    store.Value.Placement = new Placement("secondary", Edge.Bottom, 0.8, 0.9);
    store.Value.Collapsed = true;
    store.Value.Locked = true;
    store.Value.CardOrder = ["connections", "audio", "media"];
    store.Value.Player = "music.example";
    store.Value.Shortcuts.Add(new Shortcut("Project", ShortcutKind.Website, "https://example.org/"));
    Equal(true, store.Save(), "write configuration");
    var loaded = new PreferencesStore(temp).Value;
    Equal("light", loaded.Theme, "theme round trip");
    Equal(store.Value.Placement, loaded.Placement, "position round trip");
    Equal(true, loaded.Collapsed && loaded.Locked, "collapsed and locked round trip");
    Equal(true, loaded.CardOrder.SequenceEqual(store.Value.CardOrder), "ordering round trip");
    Equal(store.Value.Player, loaded.Player, "selected player round trip");
    Equal(store.Value.Shortcuts[0], loaded.Shortcuts.Single(), "shortcut round trip");
    Equal(false, File.Exists(Path.Combine(temp, "settings.json.tmp")), "atomic save cleans temporary file");
    File.WriteAllText(Path.Combine(temp, "settings.json"), "invalid JSON");
    Equal("dark", new PreferencesStore(temp).Value.Theme, "corrupt configuration defaults");
    File.WriteAllText(Path.Combine(temp, "settings.json"), """{"Placement":null,"CardOrder":["audio","audio",null],"HiddenCards":null,"Shortcuts":[null]}""");
    var repaired = new PreferencesStore(temp).Value;
    Equal(new Placement(), repaired.Placement, "null placement recovery");
    Equal("audio", repaired.CardOrder.Single(), "duplicate or null card ID recovery");
    Equal(true, repaired.HiddenCards.SetEquals(["device"]), "null visibility recovery");
    Equal(0, repaired.Shortcuts.Count, "null shortcut recovery");
}
finally
{
    if (Directory.Exists(temp))
        Directory.Delete(temp, true);
}

Equal(true, Shortcut.IsWebsite("https://example.org"), "HTTPS shortcut");
Equal(false, Shortcut.IsWebsite("file:///tmp/example"), "file URLs are separate shortcut types");
Equal(false, Shortcut.IsWebsite("ms-settings:bluetooth"), "Windows URIs are not website shortcuts");
Equal(532, StructSize("InterfaceInfo"), "WLAN_INTERFACE_INFO layout");
Equal(628, StructSize("AvailableNetwork"), "WLAN_AVAILABLE_NETWORK layout");
Equal(nint.Size == 8 ? 40 : 24, StructSize("Connection"), "WLAN_CONNECTION_PARAMETERS layout");
var dark = ReadTheme("dark");
var light = ReadTheme("light");
Equal("黑色半透明", dark.Name, "built-in dark theme");
Equal("白色半透明", light.Name, "built-in light theme");
Equal(true, dark.IsValid() && light.IsValid(), "both built-ins are usable themes");
Equal(true, dark.Opacity < 1 && light.Opacity < 1, "both built-ins are semitransparent");
var custom = JsonSerializer.Deserialize<ThemeDefinition>(JsonSerializer.Serialize(light with
{
    Name = "薄荷主题", Accent = "#225E52", Opacity = 0.8,
}));
Equal(true, custom?.IsValid() ?? false, "custom theme uses the same schema");
Equal(false, (light with { Accent = "#wrong" }).IsValid(), "malformed theme is rejected");
Console.WriteLine("Panel checks passed: placement, snapping, settings, shortcuts, themes and Wi-Fi struct layouts.");

static ThemeDefinition ReadTheme(string name)
{
    using var stream = typeof(ThemeDefinition).Assembly.GetManifestResourceStream($"DesktopPanel.Themes.{name}.json")!;
    return JsonSerializer.Deserialize<ThemeDefinition>(stream)!;
}

static NativeWindow.Rect Frame(int left, int top, int right, int bottom) =>
    new() { Left = left, Top = top, Right = right, Bottom = bottom };

static int StructSize(string name) =>
    Marshal.SizeOf(typeof(Wifi).GetNestedType(name, System.Reflection.BindingFlags.NonPublic)!);

static void Equal<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
}
