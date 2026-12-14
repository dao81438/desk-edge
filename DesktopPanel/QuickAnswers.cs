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
        else if (TryInteger(text, out ulong number, out int radix))
        {
            if (radix != 10)
                yield return new(number.ToString(Invariant), "十进制");
            if (radix != 16)
                yield return new("0x" + number.ToString("X", Invariant), "十六进制");
            if (radix != 2)
                yield return new("0b" + number.ToString("B", Invariant), "二进制");
            if (radix != 8)
                yield return new("0o" + Convert.ToString(unchecked((long)number), 8), "八进制");
        }
        else if (DateTimeOffset.TryParseExact(text,
            new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFF", "yyyy-MM-dd'T'HH:mm:ss.FFFK" },
            Invariant, DateTimeStyles.None, out var date))
        {
            foreach (var answer in Unix(date))
                yield return answer;
        }
    }

    private static bool TryInteger(string text, out ulong number, out int radix)
    {
        number = 0;
        radix = 10;
        if (text.StartsWith("dec ", StringComparison.OrdinalIgnoreCase))
            text = text[4..].TrimStart();
        else if (text.Length > 2 && text[0] == '0')
        {
            radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, 'b' => 2, _ => 10 };
            if (radix != 10)
                text = text[2..];
        }
        foreach (char digit in text)
        {
            int value = "0123456789ABCDEF".IndexOf(char.ToUpperInvariant(digit));
            if (value < 0 || value >= radix || number > (ulong.MaxValue - (ulong)value) / (ulong)radix)
                return false;
            number = number * (ulong)radix + (ulong)value;
        }
        return text.Length > 0;
    }

    private static IEnumerable<QuickAnswer> Unix(DateTimeOffset instant)
    {
        yield return new(instant.ToUnixTimeSeconds().ToString(Invariant), "Unix 时间戳 · 秒");
        yield return new(instant.ToUnixTimeMilliseconds().ToString(Invariant), "Unix 时间戳 · 毫秒");
    }
}
