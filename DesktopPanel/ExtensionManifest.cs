using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopPanel;

internal sealed record ExtensionLink(string Label, string Url);
internal sealed record ExtensionStep(string Id, string Label);

internal sealed record ExtensionManifest(int SchemaVersion, string Id, string Name, string Description,
    string? Text, ExtensionLink[]? Links, ExtensionStep[]? Checklist)
{
    [JsonIgnore]
    public string CardId => "extension:" + Id;

    [JsonIgnore]
    public bool IsValid => SchemaVersion == 1 && ExtensionSource.IsId(Id) &&
        HasText(Name, 32) && HasText(Description, 200) &&
        (Text is null || HasText(Text, 1800)) &&
        (Links is null || (Links.Length <= 12 && Links.All(link => link is not null &&
            HasText(link.Label, 50) && IsWebLink(link.Url)))) &&
        (Checklist is null || (Checklist.Length <= 18 && Checklist.All(step => step is not null &&
            ExtensionSource.IsId(step.Id) && HasText(step.Label, 80)) &&
            Checklist.Select(step => step.Id).Distinct(StringComparer.Ordinal).Count() == Checklist.Length)) &&
        (Text is not null || Links is { Length: > 0 } || Checklist is { Length: > 0 });

    internal static bool HasText(string? text, int limit) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= limit;

    internal static bool IsWebLink(string? text) =>
        text is { Length: <= 2048 } && Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
        uri.Scheme is "https" or "http" && uri.Host.Length > 0 && uri.UserInfo.Length == 0;
}

internal sealed record ExtensionSource(string Repository, string Revision, string ManifestPath)
{
    public const string DefaultPath = "desk-edge-extension.json";
    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9-]{0,47}\\z", RegexOptions.CultureInvariant);
    private static readonly Regex SegmentPattern = new("^[A-Za-z0-9_.-]{1,120}\\z", RegexOptions.CultureInvariant);

    [JsonIgnore]
    public bool IsValid => Parse(Repository, Revision, ManifestPath) is { } canonical && canonical == this;

    [JsonIgnore]
    public Uri RawUri => new($"https://raw.githubusercontent.com/{new Uri(Repository).AbsolutePath.Trim('/')}/{Revision}/{ManifestPath}");

    public bool SameProject(ExtensionSource other) =>
        Repository.Equals(other.Repository, StringComparison.OrdinalIgnoreCase) && ManifestPath == other.ManifestPath;

    public static bool IsId(string? id) => id is not null && IdPattern.IsMatch(id);

    public static ExtensionSource? Parse(string? url, string? revision, string? manifestPath)
    {
        if (url is null || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var repository) ||
            repository.Scheme != "https" || !repository.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            !repository.IsDefaultPort || repository.UserInfo.Length != 0 || repository.Query.Length != 0 || repository.Fragment.Length != 0)
            return null;

        var parts = repository.AbsolutePath.Trim('/').Split('/');
        if (parts.Length != 2)
            return null;

        string name = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        string selectedRevision = string.IsNullOrWhiteSpace(revision) ? "HEAD" : revision.Trim();
        string path = string.IsNullOrWhiteSpace(manifestPath) ? DefaultPath : manifestPath.Trim();
        if (!IsSegment(parts[0]) || !IsSegment(name) || !IsSegment(selectedRevision) ||
            path.Length > 340 || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !path.Split('/').All(IsSegment))
            return null;

        return new ExtensionSource($"https://github.com/{parts[0]}/{name}", selectedRevision, path);
    }

    private static bool IsSegment(string part) =>
        part is not "." and not ".." && SegmentPattern.IsMatch(part);
}

internal sealed record InstalledExtension(ExtensionSource Source, ExtensionManifest Manifest)
{
    [JsonIgnore]
    public bool IsValid => Source is { IsValid: true } && Manifest is { IsValid: true };
}

internal sealed record CuratedExtension(string Name, string Description, ExtensionSource Source)
{
    [JsonIgnore]
    public bool IsValid => ExtensionManifest.HasText(Name, 40) &&
        ExtensionManifest.HasText(Description, 200) && Source is { IsValid: true };
}

internal static class ExtensionRepository
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 64 * 1024,
    };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 12 };
    private static readonly ExtensionSource CatalogSource = new("https://github.com/dao81438/desk-edge", "main", "extensions/catalog.json");

    public static async Task<InstalledExtension> DownloadAsync(ExtensionSource source, CancellationToken token)
    {
        if (!source.IsValid)
            throw new FormatException();
        var bytes = await Client.GetByteArrayAsync(source.RawUri, token);
        return new(source, ParseManifest(bytes));
    }

    internal static ExtensionManifest ParseManifest(ReadOnlySpan<byte> bytes) =>
        JsonSerializer.Deserialize<ExtensionManifest>(bytes, Json) is { IsValid: true } manifest
            ? manifest : throw new FormatException();

    public static async Task<IReadOnlyList<CuratedExtension>> ReadCatalogAsync(CancellationToken token)
    {
        var bytes = await Client.GetByteArrayAsync(CatalogSource.RawUri, token);
        return ParseCatalog(bytes);
    }

    internal static IReadOnlyList<CuratedExtension> ParseCatalog(ReadOnlySpan<byte> bytes) =>
        (JsonSerializer.Deserialize<CuratedExtension[]>(bytes, Json) ?? throw new FormatException())
        .Where(entry => entry is { IsValid: true }).DistinctBy(entry => entry.Source).Take(60).ToArray();
}
