using System;
using System.Collections.Generic;
using System.Globalization;

namespace DesktopPanel;

internal sealed record QuickAnswer(string Value, string Description);

internal static class QuickAnswers
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static IEnumerable<QuickAnswer> Find(string input, DateTimeOffset now)
    {
        string text = input.Trim();
        if (text.Length is 10 or 13 && long.TryParse(text, NumberStyles.None, Invariant, out long stamp))
        {
            var instant = text.Length == 10 ? DateTimeOffset.FromUnixTimeSeconds(stamp)
                : DateTimeOffset.FromUnixTimeMilliseconds(stamp);
            yield return new(instant.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", Invariant), "本地时间");
            yield return new(instant.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Invariant), "UTC");
        }
        else if (text.Equals("now", StringComparison.OrdinalIgnoreCase) || text == "时间戳")
        {
            foreach (var answer in Unix(now))
                yield return answer;
        }
        else if (DateTimeOffset.TryParseExact(text,
            new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFF", "yyyy-MM-dd'T'HH:mm:ss.FFFK" },
            Invariant, DateTimeStyles.None, out var date))
        {
            foreach (var answer in Unix(date))
                yield return answer;
        }
    }

    private static IEnumerable<QuickAnswer> Unix(DateTimeOffset instant)
    {
        yield return new(instant.ToUnixTimeSeconds().ToString(Invariant), "Unix 时间戳 · 秒");
        yield return new(instant.ToUnixTimeMilliseconds().ToString(Invariant), "Unix 时间戳 · 毫秒");
    }
}
