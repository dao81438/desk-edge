using System;
using System.Linq;

namespace DesktopPanel;

internal sealed record ThemeDefinition(string Name, string Surface, double Opacity, string Card, double CardOpacity,
    string Border, string Text, string Muted, string Accent, string AccentText, double Radius, double Spacing)
{
    public bool IsValid()
    {
        if (string.IsNullOrWhiteSpace(Name) || !double.IsFinite(Opacity) || !double.IsFinite(CardOpacity) ||
            !double.IsFinite(Radius) || !double.IsFinite(Spacing))
            return false;
        return new[] { Surface, Card, Border, Text, Muted, Accent, AccentText }
            .All(value => value is { Length: 7 or 9 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit));
    }
}
