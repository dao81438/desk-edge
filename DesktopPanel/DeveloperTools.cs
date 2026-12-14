using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;

namespace DesktopPanel;

internal sealed record Snippet(string Name, string Body)
{
    public bool Matches(string query) => Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Body.Contains(query, StringComparison.OrdinalIgnoreCase);
}

internal enum Conversion { PrettyJson, CompactJson, Base64Encode, Base64Decode, UrlEncode, UrlDecode }

internal static class DeveloperTools
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string Label(Conversion operation) => operation switch
    {
        Conversion.PrettyJson => "JSON 格式化",
        Conversion.CompactJson => "JSON 压缩",
        Conversion.Base64Encode => "Base64 编码",
        Conversion.Base64Decode => "Base64 解码",
        Conversion.UrlEncode => "URL 参数编码",
        Conversion.UrlDecode => "URL 参数解码",
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    public static string Transform(Conversion operation, string input, int indent) => operation switch
    {
        Conversion.PrettyJson => Json(input, indent),
        Conversion.CompactJson => Json(input, 0),
        Conversion.Base64Encode => Convert.ToBase64String(Utf8.GetBytes(input)),
        Conversion.Base64Decode => Utf8.GetString(Convert.FromBase64String(input)),
        Conversion.UrlEncode => Uri.EscapeDataString(input),
        Conversion.UrlDecode => Uri.UnescapeDataString(input),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    private static string Json(string input, int indent)
    {
        using var document = JsonDocument.Parse(input);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions
        {
            Indented = indent != 0,
            IndentSize = indent,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
            document.WriteTo(writer);
        return Utf8.GetString(output.GetBuffer(), 0, (int)output.Length);
    }
}
