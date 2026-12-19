namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using System.Globalization;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The tags and categories of the publicly listed items, with the rules every route index applies: the address form
/// (<see cref="Slug"/>), the bounds, the merge of spellings and the order of the items. A store builds it from the same
/// visible items its overviews list, so that a term page never shows an item an overview hides.
/// </summary>
/// <remarks>
/// Front matter: <c>tags</c> and <c>categories</c>, a list of texts or a single text (one term). Any other shape, a
/// non-text entry, an empty address form or a text longer than <see cref="MaxTermLength"/> characters is ignored with
/// <see cref="ContentDiagnosticCodes.InvalidTerm"/>. At most <see cref="MaxTermsPerItem"/> terms per kind and item and
/// <see cref="MaxTermsPerSite"/> distinct terms per kind are read; the rest is ignored with
/// <see cref="ContentDiagnosticCodes.TermLimitExceeded"/>. Spellings with the same address form are one term; its name is
/// the spelling of the first file in ordinal order of the path, and <see cref="ContentDiagnosticCodes.TermSpellingCollision"/>
/// is raised only when the spellings differ in more than case. Items: newest first, items without a date last, then by
/// title (ignoring case), then by path.
/// </remarks>
public sealed class TermMap
{
    /// <summary>The longest term text.</summary>
    public const int MaxTermLength = 64;

    /// <summary>The most terms of one kind that an item contributes.</summary>
    public const int MaxTermsPerItem = 50;

    /// <summary>The most distinct terms of one kind.</summary>
    public const int MaxTermsPerSite = 5000;

    private static readonly (TermKind Kind, string Key)[] Kinds =
    [
        (TermKind.Tag, "tags"),
        (TermKind.Category, "categories"),
    ];

    private readonly Dictionary<(TermKind, string), Entry> _entries = [];

    private TermMap(IReadOnlyList<TermWarning> warnings) => Warnings = warnings;

    /// <summary>Gets the problems found while building the map.</summary>
    public IReadOnlyList<TermWarning> Warnings { get; }

    /// <summary>Gets an empty map.</summary>
    public static TermMap Empty { get; } = new([]);

    /// <summary>
    /// Gets the address form of a term: Unicode normalization form KC, invariant lower case, every run of characters that
    /// are not letters or digits becomes one <c>-</c>, trimmed of <c>-</c>.
    /// </summary>
    /// <remarks>
    /// A combining mark (Unicode category Mn or Mc, such as a Devanagari or Thai vowel sign) is kept when it follows a
    /// letter, a digit or another kept mark, so that terms in such scripts give a complete address. A mark without such a
    /// base counts as a separator; control and format characters (including bidirectional controls) are always
    /// separators. A term without any letter or digit, such as one that consists only of combining marks, has no address
    /// form and is invalid.
    /// </remarks>
    /// <param name="term">The term as written.</param>
    /// <returns>The slug, or <see langword="null"/> when the term is longer than <see cref="MaxTermLength"/>, is not valid text or has no letter or digit.</returns>
    public static string? Slug(string? term)
    {
        if (string.IsNullOrEmpty(term) || term.Length > MaxTermLength)
        {
            return null;
        }

        string normalized;
        try
        {
            normalized = term.Normalize(NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            return null;
        }

        var builder = new StringBuilder(normalized.Length);
        var pending = false;
        foreach (var rune in normalized.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                if (pending && builder.Length > 0)
                {
                    _ = builder.Append('-');
                }

                pending = false;
                _ = builder.Append(Rune.ToLowerInvariant(rune));
            }
            else if (!pending && builder.Length > 0 && IsCombiningMark(rune))
            {
                _ = builder.Append(rune);
            }
            else
            {
                pending = true;
            }
        }

        // The compatibility mapping can make a text longer; the address stays as bounded as the text.
        return builder.Length is 0 or > MaxTermLength ? null : builder.ToString();
    }

    private static bool IsCombiningMark(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>Builds the map of the given items.</summary>
    /// <param name="items">The publicly listed items; the order does not matter.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
    public static TermMap Build(IEnumerable<TermSource> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var warnings = new List<TermWarning>();
        var map = new TermMap(warnings);
        var counts = new Dictionary<TermKind, int>();
        foreach (var item in items.OrderBy(i => i.Path.Value, StringComparer.Ordinal))
        {
            foreach (var (kind, key) in Kinds)
            {
                if (item.FrontMatter.TryGetValue(key, out var value) && value is not null)
                {
                    map.Read(item, kind, key, value, counts, warnings);
                }
            }
        }

        foreach (var entry in map._entries.Values)
        {
            entry.Items.Sort(Compare);
        }

        return map;
    }

    /// <summary>Gets one page of the items of a term.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="slug">The slug.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size.</param>
    /// <returns>The listing, or <see langword="null"/> when no item has the term.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slug"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is less than 1 or <paramref name="pageSize"/> is outside 1 to 100.</exception>
    public TermListing? Listing(TermKind kind, string slug, int page, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(slug);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);

        if (!_entries.TryGetValue((kind, slug), out var entry))
        {
            return null;
        }

        var skip = (long)(page - 1) * pageSize;
        var paths =
            skip >= entry.Items.Count ? [] : entry.Items.Skip((int)skip).Take(pageSize).Select(i => i.Path).ToList();
        return new TermListing(entry.Name, new ListedItems(paths, entry.Items.Count));
    }

    /// <summary>Gets the terms of a kind, by name (ignoring case), then by slug.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The terms; empty when there are none.</returns>
    public IReadOnlyList<TermSummary> Terms(TermKind kind) =>
        [
            .. _entries
                .Where(e => e.Key.Item1 == kind)
                .Select(e => new TermSummary(e.Key.Item2, e.Value.Name, e.Value.Items.Count))
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Slug, StringComparer.Ordinal),
        ];

    /// <summary>Removes terms, for example because real content lies at their address.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="slugs">The slugs to remove.</param>
    public void Remove(TermKind kind, IEnumerable<string> slugs)
    {
        ArgumentNullException.ThrowIfNull(slugs);
        foreach (var slug in slugs)
        {
            _ = _entries.Remove((kind, slug));
        }
    }

    internal static int Compare(TermSource a, TermSource b)
    {
        if (a.Date is { } da && b.Date is { } db)
        {
            var byDate = db.CompareTo(da);
            if (byDate != 0)
            {
                return byDate;
            }
        }
        else if (a.Date is null != b.Date is null)
        {
            return a.Date is null ? 1 : -1;
        }

        var byTitle = StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title);
        return byTitle != 0 ? byTitle : StringComparer.Ordinal.Compare(a.Path.Value, b.Path.Value);
    }

    private void Read(
        TermSource item,
        TermKind kind,
        string key,
        object value,
        Dictionary<TermKind, int> counts,
        List<TermWarning> warnings
    )
    {
        var file = item.Path.Value;
        IEnumerable<object?> texts;
        switch (value)
        {
            case string single:
                texts = [single];
                break;
            case IEnumerable<object?> list:
                texts = list;
                break;
            default:
                warnings.Add(
                    new(
                        ContentDiagnosticCodes.InvalidTerm,
                        $"'{key}' must be a text or a list of texts; it is ignored.",
                        file
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("kind", "notTextOrList"), ("key", key)),
                    }
                );
                return;
        }

        var seen = 0;
        var perItemWarned = false;
        var siteWarned = false;
        var own = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in texts)
        {
            if (++seen > MaxTermsPerItem)
            {
                if (!perItemWarned)
                {
                    warnings.Add(
                        new(
                            ContentDiagnosticCodes.TermLimitExceeded,
                            $"'{key}' has more than {MaxTermsPerItem} entries; the rest is ignored.",
                            file
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "item"),
                                ("key", key),
                                ("limit", MaxTermsPerItem.ToString(CultureInfo.InvariantCulture))
                            ),
                        }
                    );
                    perItemWarned = true;
                }

                break;
            }

            var text = (entry as string)?.Trim();
            var slug = Slug(text);
            if (slug is null)
            {
                warnings.Add(
                    new(
                        ContentDiagnosticCodes.InvalidTerm,
                        entry is string
                            ? $"The {key} entry '{ContentDiagnosticText.Clean(Shorten(text))}' is empty, longer than {MaxTermLength} characters or has no letter or digit; it is ignored."
                            : $"A {key} entry is not a text; it is ignored.",
                        file
                    )
                    {
                        Arguments =
                            entry is string
                                ? ContentDiagnosticArguments.Of(
                                    ("kind", "invalidEntry"),
                                    ("key", key),
                                    ("value", Shorten(text)),
                                    ("limit", MaxTermLength.ToString(CultureInfo.InvariantCulture))
                                )
                                : ContentDiagnosticArguments.Of(("kind", "notText"), ("key", key)),
                    }
                );
                continue;
            }

            var name = ContentDiagnosticText.Clean(text);
            if (!_entries.TryGetValue((kind, slug), out var existing))
            {
                var count = counts.GetValueOrDefault(kind);
                if (count >= MaxTermsPerSite)
                {
                    if (!siteWarned)
                    {
                        warnings.Add(
                            new(
                                ContentDiagnosticCodes.TermLimitExceeded,
                                $"The site has more than {MaxTermsPerSite} distinct {key}; '{name}' and the rest of this file are ignored.",
                                file
                            )
                            {
                                Arguments = ContentDiagnosticArguments.Of(
                                    ("kind", "site"),
                                    ("key", key),
                                    ("limit", MaxTermsPerSite.ToString(CultureInfo.InvariantCulture)),
                                    ("name", name)
                                ),
                            }
                        );
                        siteWarned = true;
                    }

                    continue;
                }

                counts[kind] = count + 1;
                existing = _entries[(kind, slug)] = new Entry(name, file);
            }
            else if (
                !string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase) && existing.Warned.Add(name)
            )
            {
                var message =
                    $"The {key} entries '{existing.Name}' ({existing.File}) and '{name}' ({file}) have the same address '{slug}' and are merged.";
                var arguments = ContentDiagnosticArguments.Of(
                    ("key", key),
                    ("first", existing.Name),
                    ("firstFile", existing.File),
                    ("second", name),
                    ("secondFile", file),
                    ("address", slug)
                );
                warnings.Add(
                    new(ContentDiagnosticCodes.TermSpellingCollision, message, existing.File) { Arguments = arguments }
                );
                if (existing.File != file)
                {
                    warnings.Add(
                        new(ContentDiagnosticCodes.TermSpellingCollision, message, file) { Arguments = arguments }
                    );
                }
            }

            if (own.Add(slug))
            {
                existing.Items.Add(item);
            }
        }
    }

    private static string Shorten(string? text) => text is { Length: > 80 } ? text[..80] + "..." : text ?? string.Empty;

    private sealed class Entry(string name, string file)
    {
        internal string Name { get; } = name;

        internal string File { get; } = file;

        internal List<TermSource> Items { get; } = [];

        internal HashSet<string> Warned { get; } = new(StringComparer.Ordinal);
    }
}
