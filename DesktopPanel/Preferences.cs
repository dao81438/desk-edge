using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DesktopPanel;

internal enum Edge { Floating, Left, Right, Top, Bottom }
internal enum ShortcutKind { Application, Folder, Website }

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

internal sealed record Shortcut(string Title, ShortcutKind Kind, string Target)
{
    public static bool IsWebsite(string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

internal sealed class Preferences
{
    public string Theme { get; set; } = "dark";
    public Placement Placement { get; set; } = new();
    public bool Snap { get; set; } = true;
    public bool Locked { get; set; }
    public bool Pinned { get; set; }
    public bool Collapsed { get; set; }
    public string? Player { get; set; }
    public List<string> CardOrder { get; set; } = new();
    public HashSet<string> HiddenCards { get; set; } = new(StringComparer.Ordinal) { "device" };
    public List<Shortcut> Shortcuts { get; set; } = new();
}

internal sealed class PreferencesStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static string Root { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPanel");
    private readonly string filePath;
    public Preferences Value { get; }

    public PreferencesStore(string? directory = null)
    {
        filePath = Path.Combine(directory ?? Root, "settings.json");
        try
        {
            Value = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(filePath), Json) ?? new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Value = new();
        }

        Value.Placement = (Value.Placement ?? new()).Normalized();
        Value.CardOrder = (Value.CardOrder ?? new()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        Value.HiddenCards ??= new(StringComparer.Ordinal) { "device" };
        Value.Shortcuts = (Value.Shortcuts ?? new()).Where(item => item is not null &&
            !string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(item.Target) && Enum.IsDefined(item.Kind)).ToList();
    }

    public bool Save()
    {
        string temp = filePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(temp, JsonSerializer.Serialize(Value, Json));
            File.Move(temp, filePath, true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
