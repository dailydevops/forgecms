namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The language rules of <see cref="IContentRouteIndex"/>, written independently of the flat-file store: the seed files
/// are sorted into one single-language table per language (language-neutral paths), the rules inside a language are those
/// of the single-language index, and this layer adds the prefix, the file classification and the language members.
/// </summary>
public sealed partial class InMemoryContentRouteIndex
{
    private readonly LanguageSet? _multi;

    /// <summary>Gets the warnings of the language rules as code and file, for example <c>UnknownLanguage</c>.</summary>
    public IReadOnlyList<(string Code, string File)> Warnings => _multi?.Warnings ?? [];

    private sealed class LanguageSet
    {
        private readonly IReadOnlyList<RouteSeedSource> _collections;
        private readonly Dictionary<string, InMemoryContentRouteIndex> _inner = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (string Tag, string Neutral)> _origin = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Tag, string Neutral), string> _real = [];

        internal LanguageSet(
            IReadOnlyList<RouteSeedSource> collections,
            IReadOnlyList<RouteSeedFile> files,
            ReservedPrefixSet reserved,
            IReadOnlyList<SiteLanguage> languages,
            string defaultTag
        )
        {
            _collections = collections;
            Languages = languages;
            Default = languages.First(l => string.Equals(l.Tag, defaultTag, StringComparison.OrdinalIgnoreCase));

            var perLanguage = languages.ToDictionary(
                l => l.Tag,
                _ => new List<RouteSeedFile>(),
                StringComparer.Ordinal
            );
            var specificAssets = new HashSet<(string, string)>();
            var shared = new List<RouteSeedFile>();
            var markdown = new Dictionary<(string Tag, string Neutral), List<RouteSeedFile>>();
            foreach (var file in files)
            {
                var (language, neutral) = Classify(file.Path, true);
                if (language is null)
                {
                    continue;
                }

                if (!file.Path.EndsWith(".md", StringComparison.Ordinal))
                {
                    if (FolderLanguage(file.Path) is not null)
                    {
                        _ = specificAssets.Add((language.Tag, neutral));
                        perLanguage[language.Tag].Add(file with { Path = neutral });
                        _real[(language.Tag, neutral)] = file.Path;
                    }
                    else
                    {
                        shared.Add(file);
                    }

                    continue;
                }

                var key = (language.Tag, neutral);
                if (!markdown.TryGetValue(key, out var list))
                {
                    markdown[key] = list = [];
                }

                list.Add(file);
            }

            foreach (var ((tag, neutral), list) in markdown)
            {
                if (list.Count > 1)
                {
                    Warnings.AddRange(list.Select(f => (ContentDiagnosticCodes.DuplicateRoute, f.Path)));
                    continue;
                }

                perLanguage[tag].Add(list[0] with { Path = neutral });
                _real[(tag, neutral)] = list[0].Path;
                _origin[list[0].Path] = (tag, neutral);
            }

            foreach (var file in shared)
            {
                foreach (var language in languages.Where(l => !specificAssets.Contains((l.Tag, file.Path))))
                {
                    perLanguage[language.Tag].Add(file);
                    _real[(language.Tag, file.Path)] = file.Path;
                }
            }

            DropDefaultAddressesUnderOtherPrefixes(perLanguage, reserved);
            var profiles = perLanguage[Default.Tag]
                .Where(f => f.Path.StartsWith(AuthorMap.Folder + "/", StringComparison.Ordinal))
                .ToList();
            foreach (var language in languages)
            {
                _inner[language.Tag] = new InMemoryContentRouteIndex(
                    collections,
                    perLanguage[language.Tag],
                    reserved,
                    language.Tag,
                    fallbackProfiles: language == Default ? null : profiles
                );
            }
        }

        internal ReEvaluation ReEvaluate(DateTimeOffset at)
        {
            var changed = new List<ScheduledChange>();
            DateTimeOffset? next = null;
            foreach (var (tag, inner) in _inner)
            {
                var result = inner.Evaluate(at);
                changed.AddRange(result.Changed.Select(c => c with { Path = Real(tag, c.Path) }));
                if (result.NextDue is { } due && (next is not { } current || due < current))
                {
                    next = due;
                }
            }

            return new ReEvaluation(changed, next);
        }

        internal List<(string Code, string File)> Warnings { get; } = [];

        internal IReadOnlyList<SiteLanguage> Languages { get; }

        internal SiteLanguage Default { get; }

        internal InMemoryContentRouteIndex? Inner(string tag) => _inner.GetValueOrDefault(tag);

        internal SiteLanguage? Find(string tag) =>
            Languages.FirstOrDefault(l => string.Equals(l.Tag, tag, StringComparison.OrdinalIgnoreCase));

        private SiteLanguage? ByMarker(string marker) =>
            Languages.FirstOrDefault(l => string.Equals(l.Prefix, marker, StringComparison.OrdinalIgnoreCase));

        private bool InCollection(string rest) =>
            _collections.Any(c => rest.StartsWith(c.Folder + "/", StringComparison.Ordinal) || rest == c.Folder);

        private SiteLanguage? FolderLanguage(string path)
        {
            var slash = path.IndexOf('/', StringComparison.Ordinal);
            return slash > 0 && InCollection(path[(slash + 1)..]) ? ByMarker(path[..slash]) : null;
        }

        // The language of a file and its language-neutral path; null language: the file is ignored.
        private (SiteLanguage? Language, string Neutral) Classify(string path, bool report)
        {
            var neutral = path;
            SiteLanguage? folder = null;
            var slash = path.IndexOf('/', StringComparison.Ordinal);
            if (slash > 0 && InCollection(path[(slash + 1)..]))
            {
                var first = path[..slash];
                folder = ByMarker(first);
                if (folder is not null)
                {
                    neutral = path[(slash + 1)..];
                }
                else if (report && SiteLanguage.IsValidTag(first))
                {
                    Warnings.Add((ContentDiagnosticCodes.UnknownLanguage, path));
                }
            }

            SiteLanguage? suffix = null;
            if (neutral.EndsWith(".md", StringComparison.Ordinal))
            {
                var name = neutral[(neutral.LastIndexOf('/', StringComparison.Ordinal) + 1)..^3];
                var dot = name.LastIndexOf('.', StringComparison.Ordinal);
                if (dot > 0)
                {
                    var marker = name[(dot + 1)..];
                    suffix = ByMarker(marker);
                    if (suffix is not null)
                    {
                        neutral = neutral[..(neutral.Length - 3 - marker.Length - 1)] + ".md";
                    }
                    else if (report && SiteLanguage.IsValidTag(marker))
                    {
                        Warnings.Add((ContentDiagnosticCodes.UnknownLanguage, path));
                    }
                }
            }

            if (suffix is not null && folder is not null && suffix != folder)
            {
                if (report)
                {
                    Warnings.Add((ContentDiagnosticCodes.ConflictingLanguage, path));
                }

                return (null, neutral);
            }

            return (suffix ?? folder ?? Default, neutral);
        }

        internal (SiteLanguage? Language, string Neutral) ClassifyQuiet(string path) => Classify(path, false);

        private static string? FirstSegment(string address)
        {
            if (address.Length < 2 || address[0] != '/')
            {
                return null;
            }

            var end = address.IndexOf('/', 1, StringComparison.Ordinal);
            return end < 0 ? address[1..] : address[1..end];
        }

        internal SiteLanguage? OtherPrefix(string address) =>
            FirstSegment(address) is { } segment
                ? Languages.FirstOrDefault(l =>
                    l != Default && string.Equals(l.Prefix, segment, StringComparison.OrdinalIgnoreCase)
                )
                : null;

        // An address of the default language below the prefix of another language belongs to that language: the page
        // with such a derived address is dropped, a permalink or alias of that form is ignored.
        private void DropDefaultAddressesUnderOtherPrefixes(
            Dictionary<string, List<RouteSeedFile>> perLanguage,
            ReservedPrefixSet reserved
        )
        {
            var defaults = perLanguage[Default.Tag];
            var plain = defaults
                .Select(d =>
                    d with
                    {
                        FrontMatter = d
                            .FrontMatter.Where(p => p.Key is not "permalink" and not "aliases")
                            .ToDictionary(p => p.Key, p => p.Value),
                    }
                )
                .ToList();
            var probe = new InMemoryContentRouteIndex(_collections, plain, reserved, Default.Tag);
            var kept = new List<RouteSeedFile>();
            foreach (var file in defaults)
            {
                if (file.Path.EndsWith(".md", StringComparison.Ordinal))
                {
                    if (
                        probe._addresses.TryGetValue(file.Path, out var derived)
                        && OtherPrefix(derived.Address) is not null
                    )
                    {
                        Warnings.Add(
                            (ContentDiagnosticCodes.LanguagePrefixCollision, RealPath(Default.Tag, file.Path))
                        );
                        continue;
                    }

                    kept.Add(WithoutForeignAddresses(file));
                    continue;
                }

                kept.Add(file);
            }

            perLanguage[Default.Tag] = kept;
        }

        private string RealPath(string tag, string neutral) => _real.GetValueOrDefault((tag, neutral), neutral);

        private RouteSeedFile WithoutForeignAddresses(RouteSeedFile file)
        {
            var front = new Dictionary<string, object?>(file.FrontMatter);
            if (
                front.TryGetValue("permalink", out var permalink)
                && permalink is string p
                && OtherPrefix(p) is not null
            )
            {
                _ = front.Remove("permalink");
                Warnings.Add((ContentDiagnosticCodes.LanguagePrefixCollision, RealPath(Default.Tag, file.Path)));
            }

            if (front.TryGetValue("aliases", out var aliases))
            {
                var items = aliases is string s ? [s] : (aliases as IEnumerable<object?>)?.ToList();
                if (items is not null && items.Any(i => i is string a && OtherPrefix(a) is not null))
                {
                    Warnings.Add((ContentDiagnosticCodes.LanguagePrefixCollision, RealPath(Default.Tag, file.Path)));
                    front["aliases"] = items.Where(i => !(i is string a && OtherPrefix(a) is not null)).ToList();
                }
            }

            return file with
            {
                FrontMatter = front,
            };
        }

        internal string Prefixed(SiteLanguage language, string address) =>
            language == Default ? address
            : address == "/" ? $"/{language.Prefix}/"
            : $"/{language.Prefix}{address}";

        internal ContentPath Real(string tag, ContentPath neutral) => new(RealPath(tag, neutral.Value));

        internal (SiteLanguage Language, string Neutral)? OriginOf(string realPath) =>
            _origin.TryGetValue(realPath, out var o) ? (Find(o.Tag)!, o.Neutral) : null;

        internal RouteResolution Map(RouteResolution resolution, SiteLanguage language)
        {
            RouteSection? Section(RouteSection? s) => s is null ? null : s with { Path = Real(language.Tag, s.Path) };
            return resolution switch
            {
                PageRoute p => p with
                {
                    Path = Real(language.Tag, p.Path),
                    Section = Section(p.Section),
                    Language = language.Tag,
                },
                SectionOverviewRoute o => o with { Section = Section(o.Section), Language = language.Tag },
                PageAssetRoute a => a with
                {
                    Path = new AssetPath(RealPath(language.Tag, a.Path.Value)),
                    Language = language.Tag,
                },
                RouteRedirect r => r with { Target = Prefixed(language, r.Target) },
                TermRoute t => t with { Language = language.Tag },
                TermOverviewRoute t => t with { Language = language.Tag },
                AuthorRoute a => a with { Language = language.Tag },
                AuthorOverviewRoute a => a with { Language = language.Tag },
                _ => resolution,
            };
        }
    }

    private async ValueTask<RouteResolution> ResolveLanguagesAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        foreach (var language in set.Languages.Where(l => l != set.Default))
        {
            var prefix = "/" + language.Prefix;
            var inner = set.Inner(language.Tag)!;
            if (requestPath == prefix)
            {
                return await inner.ResolveAsync("/", ct).ConfigureAwait(false) is RouteNotFound
                    ? RouteNotFound.Instance
                    : new RouteRedirect(prefix + "/", false);
            }

            if (requestPath.StartsWith(prefix + "/", StringComparison.Ordinal))
            {
                var resolved = await inner.ResolveAsync(requestPath[prefix.Length..], ct).ConfigureAwait(false);
                return set.Map(resolved, language);
            }
        }

        return set.Map(
            await set.Inner(set.Default.Tag)!.ResolveAsync(requestPath, ct).ConfigureAwait(false),
            set.Default
        );
    }

    private async ValueTask<ContentAddress?> GetAddressLanguagesAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (set.OriginOf(path.Value) is not var (language, neutral))
        {
            return null;
        }

        return
            await set.Inner(language.Tag)!.GetAddressAsync(new ContentPath(neutral), ct).ConfigureAwait(false)
                is { } address
            ? address with
            {
                Address = set.Prefixed(language, address.Address),
            }
            : null;
    }

    private async ValueTask<ListedItems> GetListedLanguagesAsync(
        string collection,
        string tag,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (set.Inner(tag) is not { } inner)
        {
            ArgumentNullException.ThrowIfNull(collection);
            ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
            return new ListedItems([], 0);
        }

        var listed = await inner
            .GetListedItemsAsync(collection, folder, sort, page, pageSize, ct)
            .ConfigureAwait(false);
        return new ListedItems([.. listed.Paths.Select(p => set.Real(tag, p))], listed.TotalCount);
    }

    private async ValueTask<IReadOnlyList<LanguageVersion>> GetVersionsLanguagesAsync(
        string address,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (await ResolveLanguagesAsync(address, ct).ConfigureAwait(false) is not PageRoute page)
        {
            return [];
        }

        if (set.OriginOf(page.Path.Value) is not var (_, neutral))
        {
            return [];
        }

        var versions = new List<LanguageVersion>();
        foreach (var language in set.Languages)
        {
            var found = await set.Inner(language.Tag)!
                .GetAddressAsync(new ContentPath(neutral), ct)
                .ConfigureAwait(false);
            if (found is not null)
            {
                versions.Add(new LanguageVersion(language.Tag, set.Prefixed(language, found.Address), found.IsDraft));
            }
        }

        return versions;
    }

    private async ValueTask<IReadOnlyList<AliasRoute>> GetAliasesLanguagesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        var all = new List<AliasRoute>();
        foreach (var language in set.Languages)
        {
            foreach (var alias in await set.Inner(language.Tag)!.GetAliasesAsync(ct).ConfigureAwait(false))
            {
                all.Add(
                    alias with
                    {
                        Alias = set.Prefixed(language, alias.Alias),
                        Target = set.Prefixed(language, alias.Target),
                    }
                );
            }
        }

        return [.. all.OrderBy(a => a.Alias, StringComparer.Ordinal)];
    }

    // The language and neutral path of an item that may not exist yet; null for a file the rules ignore.
    private (SiteLanguage Language, ContentPath Neutral)? Locate(ContentPath path)
    {
        var (language, neutral) = _multi!.ClassifyQuiet(path.Value);
        return language is not null && ContentPath.TryCreate(neutral, out var n) ? (language, n) : null;
    }

    private async ValueTask<PermalinkValidation> ValidateLanguagesAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (Locate(path) is not var (language, neutral))
        {
            return PermalinkValidation.Valid;
        }

        if (language == set.Default && set.OtherPrefix(permalink) is { } other)
        {
            return new PermalinkValidation(
                false,
                ContentDiagnosticCodes.LanguagePrefixCollision,
                $"The address '{permalink}' starts with the language prefix '{other.Prefix}'."
            )
            {
                Arguments = ContentDiagnosticArguments.Of(("address", permalink), ("prefix", other.Prefix)),
            };
        }

        return await set.Inner(language.Tag)!.ValidatePermalinkAsync(neutral, permalink, ct).ConfigureAwait(false);
    }

    private async ValueTask<string?> ProspectiveLanguagesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (Locate(path) is not var (language, neutral))
        {
            return null;
        }

        if (language == set.Default && permalink is not null && set.OtherPrefix(permalink) is not null)
        {
            permalink = null;
        }

        return
            await set.Inner(language.Tag)!.GetProspectiveAddressAsync(neutral, permalink, ct).ConfigureAwait(false)
                is { } address
            ? set.Prefixed(language, address)
            : null;
    }

    private async ValueTask<IReadOnlyList<AddressCollision>> CollisionsLanguagesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (Locate(path) is not var (language, neutral))
        {
            return [];
        }

        if (language == set.Default && permalink is not null && set.OtherPrefix(permalink) is not null)
        {
            permalink = null;
        }

        var collisions = await set.Inner(language.Tag)!
            .GetProspectiveCollisionsAsync(neutral, permalink, ct)
            .ConfigureAwait(false);
        return [.. collisions.Select(c => c with { Address = set.Prefixed(language, c.Address) })];
    }

    private async ValueTask<IReadOnlyList<UnmovedFile>> UnmovedLanguagesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = _multi!;
        if (Locate(path) is not var (language, neutral))
        {
            return [];
        }

        if (language == set.Default && permalink is not null && set.OtherPrefix(permalink) is not null)
        {
            permalink = null;
        }

        return await set.Inner(language.Tag)!
            .GetProspectiveUnmovedFilesAsync(neutral, permalink, ct)
            .ConfigureAwait(false);
    }
}
