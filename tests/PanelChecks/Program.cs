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

var handle = Frame(-40, 100, 0, 180);
Equal(true, Positioning.RevealHandle(Edge.Right, handle, new() { X = -1, Y = 120 }, 5, false), "right edge shows the handle");
Equal(false, Positioning.RevealHandle(Edge.Right, handle, new() { X = -20, Y = 120 }, 5, false), "hidden handle only reacts at the edge");
Equal(true, Positioning.RevealHandle(Edge.Right, handle, new() { X = -20, Y = 120 }, 5, true), "revealed handle stays visible under the pointer");
Equal(false, Positioning.RevealHandle(Edge.Right, handle, new() { X = -1, Y = 180 }, 5, true), "leaving the handle hides it");
Equal(true, Positioning.RevealHandle(Edge.Left, handle, new() { X = -40, Y = 120 }, 5, false), "left edge trigger");
Equal(true, Positioning.RevealHandle(Edge.Top, handle, new() { X = -20, Y = 100 }, 5, false), "top edge trigger");
Equal(true, Positioning.RevealHandle(Edge.Bottom, handle, new() { X = -20, Y = 179 }, 5, false), "bottom edge trigger");

Equal(true, AutoHideDuration.IsValid(5), "minimum auto-hide interval");
Equal(true, AutoHideDuration.IsValid(3600), "maximum auto-hide interval");
Equal(30, AutoHideDuration.Normalize(3601), "out-of-range auto-hide interval falls back to 30");
Equal(30, AutoHideDuration.Normalize(0), "nonpositive auto-hide interval falls back to 30");

var hotKey = new PanelHotKey(HotKeyModifiers.Control | HotKeyModifiers.Alt, 0x20);
Equal(true, hotKey.IsValid, "Ctrl+Alt+Space is a supported shortcut");
Equal("Ctrl + Alt + 空格", hotKey.Display(), "shortcut display");
Equal(false, new PanelHotKey(HotKeyModifiers.Shift, 0x41).IsValid, "Shift plus a typing key requires another modifier");
Equal(false, new PanelHotKey(HotKeyModifiers.Control, 0x10).IsValid, "modifier keys cannot trigger the shortcut");
Equal(new LayerAppearance("#ABCDEF", 1), new LayerAppearance("#abcdef", 1.5).Normalized(), "custom layer is normalized");
Equal(new LayerAppearance(null, 0), new LayerAppearance("wrong", 0).Normalized(), "invalid color falls back without losing zero opacity");

var month = ClockSchedule.MonthGrid(new DateOnly(2028, 2, 15)).ToArray();
Equal(42, month.Length, "six calendar rows");
Equal(DayOfWeek.Monday, month[0].DayOfWeek, "week starts on Monday");
Equal(true, month.Contains(new DateOnly(2028, 2, 29)), "leap day is visible on the calendar");
Equal(DateOnly.MaxValue, ClockSchedule.MonthGrid(new DateOnly(9999, 12, 1)).Last(), "the last month stays in range");
var now = new DateTime(2026, 12, 12, 21, 30, 0);
Equal(now.Date.AddHours(22), ClockSchedule.NextLocalTime(now, new TimeOnly(22, 0)), "future time fires today");
Equal(now.Date.AddDays(1).AddHours(9), ClockSchedule.NextLocalTime(now, new TimeOnly(9, 0)), "past time fires tomorrow");
Equal(new PanelTypeface(null, null, 13), new PanelTypeface(null, "invalid", 100).Normalized(), "invalid font appearance uses defaults");

var catalog = ExtensionRepository.ParseCatalog(ReadResource("ExtensionCatalog.json"));
var example = ExtensionRepository.ParseManifest(ReadResource("ExampleExtension.json"));
var source = catalog.Single(item => item.Source.ManifestPath == "extensions/examples/focus-checklist.json").Source;
Equal("https://raw.githubusercontent.com/dao81438/desk-edge/main/extensions/examples/focus-checklist.json",
    source.RawUri.AbsoluteUri, "curated GitHub source resolves directly to the manifest");
Equal(new ExtensionSource("https://github.com/owner/repo", "HEAD", "desk-edge-extension.json"),
    ExtensionSource.Parse("https://github.com/owner/repo.git", "", ""), "repository shorthand resolves to the default branch");
Equal<ExtensionSource?>(null, ExtensionSource.Parse("https://github.com.example.org/owner/repo", "", ""),
    "only public GitHub sources are accepted");
Equal<ExtensionSource?>(null, ExtensionSource.Parse("https://github.com/owner/repo", "main", "../escape.json"),
    "repository path traversal is rejected");
Equal(false, (example with { SchemaVersion = 2 }).IsValid, "unsupported extension schema is rejected");
Equal(false, (example with { Links = [new("Local executable", "file:///C:/app.exe")] }).IsValid,
    "extension links cannot execute local programs");
Equal(false, (example with { Checklist = [new("same", "One"), new("same", "Two")] }).IsValid,
    "checklist entries need stable unique IDs");

var project = new SearchItem("OS Lab", @"D:\Projects\os-lab", "folder", "", "打开",
    Shortcut: new Shortcut("OS Lab", ShortcutKind.Folder, @"D:\Projects\os-lab"));
var snippetHit = new SearchItem("Starter", "复制代码片段", "snippet", "", "复制",
    Snippet: new Snippet("Starter", "OS Lab 模板"));
var prefixHit = new SearchItem("OS Lab tests", "run", "command", "", "运行");
SearchItem[] searchIndex = [snippetHit, prefixHit, project];
Equal(true, SearchItem.Find(searchIndex, "os lab").SequenceEqual([project, prefixHit, snippetHit]),
    "rank title before prefix and body");
Equal(project, SearchItem.Find(searchIndex, "projects   LAB").Single(), "multi-field query");
Equal(snippetHit, SearchItem.Find(searchIndex, "模板 snippet").Single(), "snippet contents and type");
Equal(0, SearchItem.Find(searchIndex, "no such item").Count(), "no matches");
Equal(true, SearchItem.Find(searchIndex, " ").SequenceEqual(searchIndex), "preserve user order");
Equal(true, project.HasTerminal && !snippetHit.HasTerminal, "only project entries support terminals");
var sampleCode = "中文 & C++ / % 😃";
foreach (var (encode, decode) in new[] { (Conversion.Base64Encode, Conversion.Base64Decode), (Conversion.UrlEncode, Conversion.UrlDecode) })
{
    var encoded = DeveloperTools.Transform(encode, sampleCode, 2);
    Equal(sampleCode, DeveloperTools.Transform(decode, encoded, 2), "Unicode encoding round trip");
}
var sampleJson = """{"n":9007199254740993,"name":"中文"}""";
var pretty = DeveloperTools.Transform(Conversion.PrettyJson, sampleJson, 4);
Equal(true, pretty.Contains("    \"n\""), "custom JSON indentation");
Equal(sampleJson, DeveloperTools.Transform(Conversion.CompactJson, pretty, 2), "lossless JSON formatting");
try
{
    DeveloperTools.Transform(Conversion.PrettyJson, "{", 2);
    throw new InvalidOperationException("Invalid JSON must fail");
}
catch (JsonException) { }
try
{
    DeveloperTools.Transform(Conversion.Base64Decode, "/w==", 2);
    throw new InvalidOperationException("Invalid UTF-8 must fail");
}
catch (System.Text.DecoderFallbackException) { }
Equal(true, ReadTheme("midnight").IsValid(), "midnight theme");
var start = new DateTimeOffset(new DateTime(2026, 12, 14, 15, 0, 0, DateTimeKind.Local));
Equal(new ClockAlarm(start.AddMinutes(25).ToUniversalTime(), "写实验报告"),
    ClockSchedule.ParseReminder("25m 写实验报告", start), "quick reminder");
Equal(start.AddDays(1).AddMinutes(-30).UtcDateTime, ClockSchedule.ParseReminder("14:30 开会", start)!.Due.UtcDateTime, "tomorrow");
Equal(start.AddSeconds(5), ClockSchedule.ParseReminder("5s", start)!.Due, "seconds");
foreach (var invalid in new[] { "0s", "169h", "24:00", "123", "2147483647h" })
    Equal<ClockAlarm?>(null, ClockSchedule.ParseReminder(invalid, start), "reject invalid quick timer");
foreach (int minutes in new[] { 5, 15 })
{
    var beforeMidnight = start.AddHours(8).AddMinutes(59);
    Equal(new ClockAlarm(beforeMidnight.AddMinutes(minutes).ToUniversalTime(), "实验报告"),
        ClockSchedule.Snooze("实验报告", beforeMidnight, minutes), "snooze keeps label across midnight");
}
Equal("2023-11-14T22:13:20.000Z", QuickAnswers.Find("1700000000", start).Last().Value, "Unix seconds");
Equal("2023-11-14T22:13:20.123Z", QuickAnswers.Find("1700000000123", start).Last().Value, "Unix milliseconds");
Equal("1700000000123", QuickAnswers.Find("2023-11-14T22:13:20.123Z", start).Last().Value, "UTC round trip");
Equal("1700000000", QuickAnswers.Find("2023-11-15T06:13:20+08:00", start).First().Value, "offset conversion");
Equal(start.ToUnixTimeSeconds().ToString(), QuickAnswers.Find("now", start).First().Value, "now");
Equal(0, QuickAnswers.Find("2026-02-30 11:30:00", start).Count(), "invalid date");
Equal("255", QuickAnswers.Find("0xff", start).First().Value, "hex to decimal");
Equal("0xFF", QuickAnswers.Find("255", start).First().Value, "decimal to hex");
Equal("493", QuickAnswers.Find("0o755", start).First().Value, "octal permissions");
Equal("10", QuickAnswers.Find("0B1010", start).First().Value, "binary input");
Equal("0x6553F100", QuickAnswers.Find("dec 1700000000", start).First().Value, "explicit radix");
Equal("0o1777777777777777777777", QuickAnswers.Find("0xFFFFFFFFFFFFFFFF", start).Last().Value, "unsigned max");
foreach (string invalidNumber in new[] { "0x", "0b2", "0o8", "18446744073709551616", "" })
    Equal(0, QuickAnswers.Find(invalidNumber, start).Count(), "invalid or overflowing integer");
Equal(768m, Calculator.Evaluate("(128 + 64)*4"), "parentheses");
Equal(0.3m, Calculator.Evaluate("0.1 + 0.2"), "decimal addition");
Equal(-5m, Calculator.Evaluate("1+2*-3"), "precedence and unary minus");
Equal(1m, Calculator.Evaluate(" 13 % 4 "), "remainder");
Equal(2m, Calculator.Evaluate("12/3/2"), "left associativity");
foreach (var bad in new[] { "1/0", "1.2.3", "(2+3", "2 +", "3 4", "1;exit", new string('9', 40) })
{
    try
    {
        Calculator.Evaluate(bad);
        throw new InvalidOperationException("invalid expression accepted: " + bad);
    }
    catch (Exception error) when (error is FormatException or ArithmeticException) { }
}
var temp = Path.Combine(Path.GetTempPath(), "desktop-panel-checks-" + Guid.NewGuid());
try
{
    var blockedPath = Path.Combine(temp, "blocked");
    var blocked = new PreferencesStore(blockedPath);
    Directory.CreateDirectory(Path.Combine(blockedPath, "settings.json"));
    blocked.Value.ClockDraft = "draft should not leak into abandoned temporary files";
    Equal(false, blocked.Save(), "report interrupted replacement");
    Equal(0, Directory.GetFiles(blockedPath).Length, "failed save cleans temporary settings");
    Directory.Delete(Path.Combine(blockedPath, "settings.json"));
    Equal(true, blocked.Save(), "retry succeeds when destination becomes writable");
    Equal(blocked.Value.ClockDraft, new PreferencesStore(blockedPath).Value.ClockDraft, "retried draft");

    var store = new PreferencesStore(temp);
    Equal("dark", store.Value.Theme, "default theme");
    Equal(true, store.Value.HiddenCards.SetEquals(["device"]), "default cards");
    Equal<PanelHotKey?>(null, store.Value.OpenHotKey, "shortcut is opt-in");
    Equal(false, store.Value.AutoHide, "auto-hide is opt-in");
    Equal(30, store.Value.AutoHideSeconds, "auto-hide default timeout");
    store.Value.AutoHide = true;
    store.Value.AutoHideSeconds = 75;
    Equal<LayerAppearance?>(null, store.Value.BackgroundAppearance, "legacy settings use the theme background");
    store.Value.Snippets.Add(new("Demo", sampleCode));
    store.Value.JsonIndent = 4;
    store.Value.LastConversion = Conversion.UrlDecode;
    store.Value.Theme = "light";
    store.Value.Typeface = new PanelTypeface("Segoe UI", "#AABBCC", 19);
    store.Value.Alarm = new ClockAlarm(new DateTimeOffset(2026, 12, 12, 18, 20, 0, TimeSpan.Zero), "测试提醒");
    store.Value.ClockDraft = "  第一行\r\n第二行  ";
    store.Value.Memos.Add("带中文的备忘");
    store.Value.CalendarNotes[new DateOnly(2026, 12, 12)] = "今日备注";
    store.Value.OpenHotKey = hotKey;
    store.Value.SearchHotKey = new PanelHotKey(HotKeyModifiers.Control | HotKeyModifiers.Alt, 0x4B);
    Equal(false, store.Value.SolidBackground, "existing profiles keep translucency");
    store.Value.SolidBackground = true;
    store.Value.BackgroundAppearance = new LayerAppearance("#334455", 0.68);
    store.Value.CardAppearance = new LayerAppearance("#223344", 0);
    store.Value.EdgeMarkerAppearance = new LayerAppearance("#d211ed", 0.45);
    store.Value.Placement = new Placement("secondary", Edge.Bottom, 0.8, 0.9);
    store.Value.Collapsed = true;
    store.Value.Locked = true;
    store.Value.CardOrder = ["connections", "audio", "media"];
    store.Value.Player = "music.example";
    store.Value.Shortcuts.Add(new Shortcut("Project", ShortcutKind.Website, "https://example.org/", @"C:\Apps\Browser\Browser.exe"));
    store.Value.Extensions.Add(new(source, example));
    store.Value.ExtensionChecklist[example.Id] = ["task"];
    var command = new Shortcut("命令", ShortcutKind.Command, "dir /b", WorkingDirectory: @"C:\My Files");
    store.Value.Shortcuts.Add(command);
    Equal(true, store.Save(), "write configuration");
    var loaded = new PreferencesStore(temp).Value;
    Equal(true, loaded.Snippets.Single().Matches("c++"), "search restored snippet body");
    Equal(4, loaded.JsonIndent, "JSON indentation restored");
    Equal(Conversion.UrlDecode, loaded.LastConversion, "last tool restored");
    Equal("light", loaded.Theme, "theme round trip");
    Equal(source, loaded.Extensions.Single().Source, "installed source round trip");
    Equal(example.CardId, loaded.Extensions.Single().Manifest.CardId, "extension module remains available offline");
    Equal(true, loaded.ExtensionChecklist[example.Id].SetEquals(["task"]), "checklist selection round trip");
    Equal(store.Value.Typeface, loaded.Typeface, "custom font round trip");
    Equal(store.Value.Alarm, loaded.Alarm, "clock alarm round trip");
    Equal(store.Value.ClockDraft, loaded.ClockDraft, "multiline clock draft round trip preserves whitespace");
    Equal("带中文的备忘", loaded.Memos.Single(), "memo round trip");
    Equal("今日备注", loaded.CalendarNotes[new DateOnly(2026, 12, 12)], "dated note round trip");
    Equal(store.Value.SearchHotKey, loaded.SearchHotKey, "separate search hotkey");
    Equal(hotKey, loaded.OpenHotKey, "hotkey round trip");
    Equal(true, loaded.AutoHide, "auto-hide setting round trip");
    Equal(75, loaded.AutoHideSeconds, "auto-hide duration round trip");
    Equal(true, loaded.SolidBackground, "solid mode persists without replacing custom opacity");
    Equal(store.Value.BackgroundAppearance, loaded.BackgroundAppearance, "background styling round trip");
    Equal(store.Value.CardAppearance, loaded.CardAppearance, "card styling and zero opacity round trip");
    Equal(new LayerAppearance("#D211ED", 0.45), loaded.GetAppearance(AppearanceLayer.EdgeMarker), "edge marker color and opacity round trip");
    Equal(store.Value.BackgroundAppearance, loaded.GetAppearance(AppearanceLayer.Background), "marker styling leaves the background independent");
    Equal(store.Value.Placement, loaded.Placement, "position round trip");
    Equal(true, loaded.Collapsed && loaded.Locked, "collapsed and locked round trip");
    Equal(true, loaded.CardOrder.SequenceEqual(store.Value.CardOrder), "ordering round trip");
    Equal(store.Value.Player, loaded.Player, "selected player round trip");
    Equal(store.Value.Shortcuts[0], loaded.Shortcuts[0], "shortcut round trip");
    Equal(command, loaded.Shortcuts[1], "command and working directory round trip");
    Equal(true, Shortcut.IsCommand("echo done & dir /b"), "a command retains shell operators");
    Equal(false, Shortcut.IsCommand("dir\r\n"), "reject multiline commands");
    Equal(0, Directory.GetFiles(temp, "settings.json*.tmp").Length, "atomic save cleans temporary file");
    PreferencesStore lockedStore;
    using (File.Open(Path.Combine(temp, "settings.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        lockedStore = new PreferencesStore(temp);
    Equal(true, lockedStore.ReadOnly, "read error marks session read-only");
    Equal(false, lockedStore.Save(), "startup read failure must not overwrite settings after unlock");
    Equal(store.Value.ClockDraft, new PreferencesStore(temp).Value.ClockDraft, "original draft survives lock");
    File.WriteAllText(Path.Combine(temp, "settings.json"), "invalid JSON");
    var damaged = new PreferencesStore(temp);
    Equal("dark", damaged.Value.Theme, "corrupt configuration defaults");
    damaged.Value.ClockDraft = "recovered session";
    Equal(true, damaged.Save(), "new preferences after malformed JSON");
    var backups = Directory.GetFiles(temp, "settings.invalid-*.json");
    Equal(1, backups.Length, "retain damaged settings before saving defaults");
    Equal("invalid JSON", File.ReadAllText(backups.Single()), "original data kept verbatim");
    Equal("recovered session", new PreferencesStore(temp).Value.ClockDraft, "new settings remain readable");
    Equal(true, damaged.Save(), "subsequent save");
    Equal(1, Directory.GetFiles(temp, "settings.invalid-*.json").Length, "one backup per malformed file");
    File.WriteAllText(Path.Combine(temp, "settings.json"), """{"Placement":null,"CardOrder":["audio","audio",null],"HiddenCards":null,"Shortcuts":[null]}""");
    var repaired = new PreferencesStore(temp).Value;
    Equal(new Placement(), repaired.Placement, "null placement recovery");
    Equal("audio", repaired.CardOrder.Single(), "duplicate or null card ID recovery");
    Equal(true, repaired.HiddenCards.SetEquals(["device"]), "null visibility recovery");
    Equal(0, repaired.Shortcuts.Count, "null shortcut recovery");
    File.WriteAllText(Path.Combine(temp, "settings.json"), """{"HiddenCards":["clock","device"],"Shortcuts":[{"Title":"Example","Kind":2,"Target":"https://example.org/"}],"Memos":null,"CalendarNotes":null,"Typeface":null}""");
    var legacy = new PreferencesStore(temp).Value;
    Equal(false, legacy.HiddenCards.Contains("clock"), "the default clock always remains available");
    Equal<string?>(null, legacy.Shortcuts.Single().Browser, "older URLs continue to use the default browser");
    Equal(new PanelTypeface(null, null), legacy.Typeface, "older settings use the default font");
    Equal<LayerAppearance?>(null, legacy.GetAppearance(AppearanceLayer.EdgeMarker), "older settings use the default edge marker");
    Equal("", legacy.ClockDraft, "older settings start with an empty clock draft");
    Equal(0, legacy.Memos.Count + legacy.CalendarNotes.Count, "missing clock data defaults to empty");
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
if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("PANEL_TEST_AUTOSTART") == "1")
{
    var initial = AutoStart.Read();
    Equal(true, initial.Available, "startup registry can be read");
    Equal(false, initial.Enabled, "autostart is off on the clean Windows runner");
    try
    {
        Equal(true, AutoStart.SetEnabled(true), "register startup for current user");
        Equal(new AutoStart.State(true, true, true), AutoStart.Read(), "startup points to the current executable");
    }
    finally
    {
        Equal(true, AutoStart.SetEnabled(false), "remove startup registration");
    }
    Equal(false, AutoStart.Read().Enabled, "autostart is off after removal");
}
Console.WriteLine("Panel checks passed: placement, hover, auto-hide settings, global shortcut settings, appearance, clock, calendar, browser shortcuts, GitHub extensions, conversions, snippets, themes and Wi-Fi struct layouts.");

static byte[] ReadResource(string name)
{
    using var stream = typeof(ExtensionManifest).Assembly.GetManifestResourceStream(name)!;
    using var buffer = new MemoryStream();
    stream.CopyTo(buffer);
    return buffer.ToArray();
}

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
