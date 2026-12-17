namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using System.Collections;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// In-memory <see cref="IContentRouteIndex"/> for tests, built from seed collections and files. It implements the
/// lookup rules of the concept independently of the flat-file store: every file claims a route; a route claimed
/// by more than one file is not served.
/// </summary>
public sealed partial class InMemoryContentRouteIndex : IContentRouteIndex
{
    private readonly Dictionary<string, RouteResolution> _routes;

    /// <summary>Initializes a new instance of the <see cref="InMemoryContentRouteIndex"/> class.</summary>
    /// <param name="collections">The collections, in configuration order.</param>
    /// <param name="files">The files below the content root.</param>
    public InMemoryContentRouteIndex(IEnumerable<RouteSeedSource> collections, IEnumerable<RouteSeedFile> files)
    {
        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(files);

        var all = files.ToList();
        var claims = new List<(string Route, RouteResolution Result)>();
        foreach (var collection in collections)
        {
            claims.AddRange(Claims(collection, all));
        }

        _routes = claims
            .GroupBy(c => c.Route, StringComparer.Ordinal)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().Result, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}-")]
    private static partial Regex DatePrefix();

    /// <inheritdoc/>
    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(requestPath);

        return ValueTask.FromResult(_routes.GetValueOrDefault(requestPath) ?? RouteNotFound.Instance);
    }

    // Every claim is (route, result). A route that appears twice is dropped by the caller.
    private static List<(string Route, RouteResolution Result)> Claims(
        RouteSeedSource collection,
        List<RouteSeedFile> allFiles
    )
    {
        var slug = collection.Pattern.Contains("{slug}", StringComparison.Ordinal);
        var prefix = collection.Folder + "/";
        var files = allFiles
            .Where(f => f.Path.StartsWith(prefix, StringComparison.Ordinal))
            .Select(f => (File: f, Rel: f.Path[prefix.Length..]))
            .Where(f =>
                !f.Rel.Split('/').Any(s => s.StartsWith('.', StringComparison.Ordinal)) && !IsPrivate(Name(f.Rel))
            )
            .ToList();
        var sections = files.Where(f => Name(f.Rel) == "_index.md").ToDictionary(f => Dir(f.Rel), f => f.File);

        string Route(string value) =>
            collection
                .Pattern.Replace("{path}", value, StringComparison.Ordinal)
                .Replace("{slug}", value, StringComparison.Ordinal)
                .TrimEnd('/')
                is { Length: > 0 } r
                ? r
                : "/";

        string PageRoute(string rel)
        {
            var name = Name(rel)[..^3];
            var dir = Dir(rel);
            if (name == "index")
            {
                return Route(slug ? Name(dir) : dir);
            }

            return Route(
                slug ? DatePrefix().Replace(name, string.Empty)
                : dir.Length == 0 ? name
                : dir + "/" + name
            );
        }

        var pages = files.Where(f => f.Rel.EndsWith(".md", StringComparison.Ordinal) && Name(f.Rel) != "_index.md");
        var result = new List<(string, RouteResolution)>();
        var served = new Dictionary<string, (RouteSeedFile File, string Rel)>();
        foreach (var group in pages.GroupBy(p => PageRoute(p.Rel), StringComparer.Ordinal))
        {
            var candidates = group
                .OrderBy(p => Name(p.Rel) == "index.md" ? 0 : 1)
                .ThenBy(p => p.Rel, StringComparer.Ordinal)
                .ToList();
            if (slug && candidates.Count > 1)
            {
                result.Add((group.Key, RouteNotFound.Instance));
                result.Add((group.Key, RouteNotFound.Instance));
                continue;
            }

            var winner = candidates[0];
            served[group.Key] = winner;
            var meta = Merged(winner.File, winner.Rel, sections);
            var draft = IsDraft(meta);
            result.Add(
                (
                    group.Key,
                    new PageRoute(
                        new ContentPath(winner.File.Path),
                        new ContentId(IdOf(winner.File, meta)),
                        collection.Name,
                        meta,
                        draft,
                        NearestSection(Dir(winner.Rel), sections)
                    )
                )
            );

            if (Name(winner.Rel) == "index.md")
            {
                var asset = string.Equals(group.Key, "/", StringComparison.Ordinal) ? string.Empty : group.Key;
                result.AddRange(
                    files
                        .Where(f => !f.Rel.EndsWith(".md", StringComparison.Ordinal) && Dir(f.Rel) == Dir(winner.Rel))
                        .Select(f =>
                            (
                                asset + "/" + Name(f.Rel),
                                (RouteResolution)new PageAssetRoute(new AssetPath(f.File.Path), draft)
                            )
                        )
                );
            }
        }

        var overviewDirs = served
            .Values.Where(s => !IsDraft(Merged(s.File, s.Rel, sections)))
            .SelectMany(s => slug ? [string.Empty] : DirsUp(Dir(s.Rel)))
            .Distinct(StringComparer.Ordinal);
        foreach (var dir in overviewDirs)
        {
            var route = Route(dir);
            if (served.ContainsKey(route))
            {
                continue;
            }

            _ = sections.TryGetValue(dir, out var section);
            var title =
                section is not null && section.FrontMatter.TryGetValue("title", out var t) && t is string text ? text
                : dir.Length == 0 ? collection.Name
                : Capitalize(Name(dir).Replace('-', ' ').Replace('_', ' '));
            result.Add(
                (
                    route,
                    new SectionOverviewRoute(
                        collection.Name,
                        new ContentPath(slug || dir.Length == 0 ? collection.Folder : collection.Folder + "/" + dir),
                        title,
                        section is null ? null : ToSection(section)
                    )
                )
            );
        }

        return result;
    }

    private static bool IsPrivate(string name) => name.StartsWith('_', StringComparison.Ordinal) && name != "_index.md";

    private static string Name(string path) => path[(path.LastIndexOf('/', StringComparison.Ordinal) + 1)..];

    private static string Dir(string path) =>
        path.LastIndexOf('/', StringComparison.Ordinal) is var i and >= 0 ? path[..i] : string.Empty;

    private static IEnumerable<string> DirsUp(string dir)
    {
        for (var d = dir; ; d = Dir(d))
        {
            yield return d;
            if (d.Length == 0)
            {
                yield break;
            }
        }
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static RouteSection ToSection(RouteSeedFile file) =>
        new(new ContentPath(file.Path), file.FrontMatter, file.Body);

    private static RouteSection? NearestSection(string dir, Dictionary<string, RouteSeedFile> sections) =>
        DirsUp(dir).Where(sections.ContainsKey).Select(d => ToSection(sections[d])).FirstOrDefault();

    private static bool IsDraft(Dictionary<string, object?> meta) => meta.TryGetValue("draft", out var d) && d is true;

    private static Guid IdOf(RouteSeedFile file, Dictionary<string, object?> meta) =>
        meta.TryGetValue("id", out var id) && id is string text && Guid.TryParse(text, out var guid)
            ? guid
            : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(file.Path))[..16]);

    // Section cascades from the root down, a nearer section wins, the page's own front matter wins over all.
    private static Dictionary<string, object?> Merged(
        RouteSeedFile page,
        string rel,
        Dictionary<string, RouteSeedFile> sections
    )
    {
        var meta = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var dir in DirsUp(Dir(rel)).Reverse())
        {
            if (
                sections.TryGetValue(dir, out var section)
                && section.FrontMatter.TryGetValue("cascade", out var cascade)
                && cascade is IDictionary map
            )
            {
                foreach (DictionaryEntry entry in map)
                {
                    meta[(string)entry.Key] = entry.Value;
                }
            }
        }

        foreach (var (key, value) in page.FrontMatter)
        {
            meta[key] = value;
        }

        return meta;
    }
}
