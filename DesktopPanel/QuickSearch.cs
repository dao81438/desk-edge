using System;
using System.Collections.Generic;
using System.Linq;

namespace DesktopPanel;

internal sealed record SearchItem(string Title, string Detail, string Keywords, string Glyph, string Verb,
    Shortcut? Shortcut = null, Snippet? Snippet = null, Action? Open = null, Func<string?>? Execute = null, string? CopyText = null)
{
    public override string ToString() => Title;

    public bool HasTerminal => Shortcut?.Kind == ShortcutKind.Folder ||
        (Shortcut?.Kind == ShortcutKind.Command && !string.IsNullOrWhiteSpace(Shortcut.WorkingDirectory));

    public static IEnumerable<SearchItem> Find(IEnumerable<SearchItem> items, string query)
    {
        string trimmed = query.Trim();
        if (trimmed.Length == 0)
            return items;

        var terms = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return items.Select(item => (Item: item, Score: item.Rank(trimmed, terms)))
            .Where(match => match.Score >= 0)
            .OrderBy(match => match.Score)
            .Select(match => match.Item);
    }

    private int Rank(string query, string[] terms)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (Title.Equals(query, comparison))
            return 0;
        if (Title.StartsWith(query, comparison))
            return 1;
        if (Title.Contains(query, comparison))
            return 2;

        int rank = 3;
        foreach (string term in terms)
        {
            if (Title.Contains(term, comparison))
                continue;
            if (Detail.Contains(term, comparison) || Keywords.Contains(term, comparison))
                rank = Math.Max(rank, 4);
            else if (Snippet?.Body.Contains(term, comparison) == true)
                rank = 5;
            else
                return -1;
        }
        return rank;
    }
}
