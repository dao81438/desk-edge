using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace DesktopPanel;

internal enum Edge { Floating, Left, Right, Top, Bottom }
internal enum ShortcutKind { Application, Folder, Website, Command }
internal enum AppearanceLayer { Background, Cards, EdgeMarker }

internal sealed record Placement(string Monitor = "", Edge Edge = Edge.Right, double X = 1, double Y = 0.12)
{
    public Placement Normalized() => this with
    {
        Monitor = Monitor ?? "",
        Edge = Enum.IsDefined(Edge) ? Edge : Edge.Right,
        X = double.IsFinite(X) ? Math.Clamp(X, 0, 1) : 1,
        Y = double.IsFinite(Y) ? Math.Clamp(Y, 0, 1) : 0.12,
    };
}

internal sealed record Shortcut(string Title, ShortcutKind Kind, string Target, string? Browser = null, string? WorkingDirectory = null)
{
    public static bool IsCommand(string command) =>
        !string.IsNullOrWhiteSpace(command) && command.IndexOfAny(['\r', '\n', '\0']) < 0;

    public static bool IsWebsite(string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

[Flags]
internal enum HotKeyModifiers : uint { Alt = 1, Control = 2, Shift = 4, Windows = 8 }

internal sealed record PanelHotKey(HotKeyModifiers Modifiers, uint Key)
{
    public bool IsValid =>
        (Modifiers & (HotKeyModifiers.Alt | HotKeyModifiers.Control | HotKeyModifiers.Windows)) != 0 &&
        ((uint)Modifiers & ~15u) == 0 &&
        Key is 0x20 or >= 0x25 and <= 0x28 or >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0x70 and <= 0x87;

    public string Display()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotKeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotKeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotKeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotKeyModifiers.Windows)) parts.Add("Win");
        parts.Add(Key switch
        {
            0x20 => "空格", 0x25 => "←", 0x26 => "↑", 0x27 => "→", 0x28 => "↓",
            >= 0x70 and <= 0x87 => $"F{Key - 0x6F}",
            _ => ((char)Key).ToString(),
        });
        return string.Join(" + ", parts);
    }
}

internal sealed record LayerAppearance(string? Color, double? Opacity)
{
    public static bool IsRgb(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    public LayerAppearance Normalized() => new(
        IsRgb(Color) ? Color!.ToUpperInvariant() : null,
        Opacity is { } value && double.IsFinite(value) ? Math.Clamp(value, 0, 1) : null);
}

internal static class AutoHideDuration
{
    public const int DefaultSeconds = 30;
    public const int MinimumSeconds = 5;
    public const int MaximumSeconds = 3600;

    public static bool IsValid(int seconds) => seconds is >= MinimumSeconds and <= MaximumSeconds;

    public static int Normalize(int seconds) => IsValid(seconds) ? seconds : DefaultSeconds;
}

internal sealed record PanelTypeface(string? Family, string? Color, int Size = 13)
{
    public const int MinimumSize = 11;
    public const int MaximumSize = 22;

    public PanelTypeface Normalized() => new(
        Family is { Length: > 0 and <= 120 } ? Family.Trim() : null,
        LayerAppearance.IsRgb(Color) ? Color!.ToUpperInvariant() : null,
        Size is >= MinimumSize and <= MaximumSize ? Size : 13);
}

internal sealed record ClockAlarm(DateTimeOffset Due, string Label);

internal static class ClockSchedule
{
    public static ClockAlarm Snooze(string label, DateTimeOffset now, int minutes) =>
        new(now.ToUniversalTime().AddMinutes(minutes), label);

    public static ClockAlarm? ParseReminder(string query, DateTimeOffset now)
    {
        var parts = query.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        var token = parts[0].ToLowerInvariant();
        string label = parts.Length == 2 && parts[1].Length > 0 ? parts[1] : "定时提醒";
        if (token.Length < 2 || label.Length > 100)
            return null;

        DateTimeOffset due;
        if (TimeOnly.TryParseExact(token, new[] { "HH:mm", "H:mm" }, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var time))
        {
            var local = NextLocalTime(now.LocalDateTime, time);
            if (TimeZoneInfo.Local.IsInvalidTime(local))
                return null;
            due = new DateTimeOffset(local);
        }
        else
        {
            int seconds = token[^1] switch { 's' => 1, 'm' => 60, 'h' => 3600, _ => 0 };
            if (seconds == 0 || !int.TryParse(token.AsSpan(0, token.Length - 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out int count) || count < 1 || count > 604800 / seconds)
                return null;
            due = now.AddSeconds(count * seconds);
        }
        return new ClockAlarm(due.ToUniversalTime(), label);
    }

    public static DateTime NextLocalTime(DateTime now, TimeOnly time)
    {
        DateTime next = now.Date + time.ToTimeSpan();
        return next > now ? next : next.AddDays(1);
    }

    public static IEnumerable<DateOnly> MonthGrid(DateOnly month)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        int weekday = ((int)first.DayOfWeek + 6) % 7;
        for (int i = 0; i < 42; i++)
        {
            int day = first.DayNumber + i - weekday;
            if (day >= DateOnly.MinValue.DayNumber && day <= DateOnly.MaxValue.DayNumber)
                yield return DateOnly.FromDayNumber(day);
        }
    }
}

internal sealed class Preferences
{
    public string Theme { get; set; } = "dark";
    public PanelHotKey? SearchHotKey { get; set; }
    public PanelHotKey? OpenHotKey { get; set; }
    public PanelTypeface Typeface { get; set; } = new(null, null);
    public ClockAlarm? Alarm { get; set; }
    public List<Snippet> Snippets { get; set; } = [];
    public Conversion LastConversion { get; set; }
    public int JsonIndent { get; set; } = 2;
    public string ClockDraft { get; set; } = "";
    // Preserve notes written by versions that included the memo editor.
    public List<string> Memos { get; set; } = new();
    public Dictionary<DateOnly, string> CalendarNotes { get; set; } = new();
    public bool SolidBackground { get; set; }
    public LayerAppearance? BackgroundAppearance { get; set; }
    public LayerAppearance? CardAppearance { get; set; }
    public LayerAppearance? EdgeMarkerAppearance { get; set; }

    public LayerAppearance? GetAppearance(AppearanceLayer layer) => layer switch
    {
        AppearanceLayer.Background => BackgroundAppearance,
        AppearanceLayer.Cards => CardAppearance,
        _ => EdgeMarkerAppearance,
    };
    public Placement Placement { get; set; } = new();
    public bool Snap { get; set; } = true;
    public bool Locked { get; set; }
    public bool Pinned { get; set; }
    public bool Collapsed { get; set; }
    public bool AutoHide { get; set; }
    public int AutoHideSeconds { get; set; } = AutoHideDuration.DefaultSeconds;
    public string? Player { get; set; }
    public List<string> CardOrder { get; set; } = new();
    public HashSet<string> HiddenCards { get; set; } = new(StringComparer.Ordinal) { "device" };
    public List<Shortcut> Shortcuts { get; set; } = new();
    public List<InstalledExtension> Extensions { get; set; } = new();
    public Dictionary<string, HashSet<string>> ExtensionChecklist { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class PreferencesStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static string Root { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPanel");
    private readonly string filePath;
    private bool invalidJson;
    public Preferences Value { get; }
    public bool ReadOnly { get; }

    public PreferencesStore(string? directory = null)
    {
        filePath = Path.Combine(directory ?? Root, "settings.json");
        try
        {
            Value = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(filePath), Json) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            invalidJson = true;
            Value = new();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            Value = new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ReadOnly = true;
            Value = new();
        }

        if (Value.OpenHotKey is { IsValid: false })
            Value.OpenHotKey = null;
        if (Value.SearchHotKey is { IsValid: false } || Value.SearchHotKey == Value.OpenHotKey)
            Value.SearchHotKey = null;
        Value.BackgroundAppearance = Value.BackgroundAppearance?.Normalized();
        Value.CardAppearance = Value.CardAppearance?.Normalized();
        Value.EdgeMarkerAppearance = Value.EdgeMarkerAppearance?.Normalized();
        Value.Typeface = (Value.Typeface ?? new(null, null)).Normalized();
        Value.Snippets = (Value.Snippets ?? []).Where(item => item is not null &&
            !string.IsNullOrWhiteSpace(item.Name) && !string.IsNullOrEmpty(item.Body)).ToList();
        if (!Enum.IsDefined(Value.LastConversion))
            Value.LastConversion = Conversion.PrettyJson;
        if (Value.JsonIndent is not (2 or 4))
            Value.JsonIndent = 2;
        Value.ClockDraft ??= "";
        Value.Memos = (Value.Memos ?? []).Where(text => !string.IsNullOrWhiteSpace(text)).ToList();
        Value.CalendarNotes = (Value.CalendarNotes ?? []).Where(note => !string.IsNullOrWhiteSpace(note.Value)).ToDictionary();
        if (Value.Alarm is { } alarm && string.IsNullOrWhiteSpace(alarm.Label))
            Value.Alarm = alarm with { Label = "定时提醒" };
        Value.AutoHideSeconds = AutoHideDuration.Normalize(Value.AutoHideSeconds);
        Value.Placement = (Value.Placement ?? new()).Normalized();
        if (Value.Collapsed && Value.Placement.Edge == Edge.Floating)
            Value.Placement = Value.Placement with { Edge = Edge.Right };
        Value.CardOrder = (Value.CardOrder ?? new()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        Value.HiddenCards ??= new(StringComparer.Ordinal) { "device" };
        Value.HiddenCards.Remove("clock");
        Value.Extensions = (Value.Extensions ?? []).Where(item => item is { IsValid: true })
            .DistinctBy(item => item.Manifest.Id).ToList();
        Value.ExtensionChecklist = (Value.ExtensionChecklist ?? []).Where(item => item.Value is not null)
            .ToDictionary(StringComparer.Ordinal);
        Value.Shortcuts = (Value.Shortcuts ?? new()).Where(item => item is not null &&
            !string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(item.Target) && Enum.IsDefined(item.Kind)).ToList();
    }

    public bool Save()
    {
        if (ReadOnly)
            return false;
        string temp = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(temp, JsonSerializer.Serialize(Value, Json));
            if (invalidJson)
            {
                string backup = Path.Combine(Path.GetDirectoryName(filePath)!, $"settings.invalid-{Guid.NewGuid():N}.json");
                File.Replace(temp, filePath, backup);
                invalidJson = false;
            }
            else
                File.Move(temp, filePath, true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A locked directory can prevent both the replacement and cleanup.
            }
            return false;
        }
    }
}
