namespace NetEvolve.ForgeCMS.Tests.Contracts.Search;

using System.Globalization;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>
/// Minimal reference implementation of <see cref="ISearchIndex"/> for tests: a dictionary and a full scan per query.
/// It is simple and correct, not fast, and exists so that the contract suite can be checked against one implementation.
/// </summary>
public sealed class InMemorySearchIndex : ISearchIndex
{
    private const int TitleWeight = 4;
    private const int TagWeight = 2;
    private const int BodyWeight = 1;
    private const int SnippetLead = 60;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private SearchIndexState _state = SearchIndexState.Building;

    /// <inheritdoc/>
    public ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        List<(Entry Entry, int Score)> candidates;
        SearchIndexState state;
        lock (_gate)
        {
            state = _state;
            candidates = [];
            foreach (var entry in _entries.Values.OrderBy(e => e.Document.Path.Value, StringComparer.Ordinal))
            {
                var score = Score(entry, query.Terms);
                if (score > 0)
                {
                    candidates.Add((entry, score));
                    if (candidates.Count == SearchLimits.MaxCandidates)
                    {
                        break;
                    }
                }
            }
        }

        var hits = candidates
            .OrderByDescending(c => c.Score)
            .ThenByDescending(c => c.Entry.Document.Date.HasValue)
            .ThenByDescending(c => c.Entry.Document.Date?.UtcDateTime)
            .ThenBy(c => c.Entry.Document.Path.Value, StringComparer.Ordinal)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(c => new SearchHit(
                c.Entry.Document.Path,
                c.Entry.Document.Title,
                Snippet(c.Entry.Body, query.Terms),
                c.Entry.Document.Date
            ))
            .ToList();

        return ValueTask.FromResult(new SearchResult(hits, candidates.Count, state));
    }

    /// <inheritdoc/>
    public ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        var entry = new Entry(document);
        lock (_gate)
        {
            if (_entries.ContainsKey(document.Path.Value) || _entries.Count < SearchLimits.MaxDocuments)
            {
                _entries[document.Path.Value] = entry;
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _ = _entries.Remove(path.Value);
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();

        var fresh = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            if (fresh.ContainsKey(document.Path.Value))
            {
                fresh[document.Path.Value] = new Entry(document);
            }
            else if (fresh.Count < SearchLimits.MaxDocuments)
            {
                fresh[document.Path.Value] = new Entry(document);
            }
        }

        lock (_gate)
        {
            _entries.Clear();
            foreach (var pair in fresh)
            {
                _entries[pair.Key] = pair.Value;
            }

            _state = SearchIndexState.Ready;
        }

        return ValueTask.CompletedTask;
    }

    private static int Score(Entry entry, IReadOnlyList<string> terms)
    {
        var total = 0;
        foreach (var term in terms)
        {
            var score =
                (HasPrefix(entry.TitleWords, term) ? TitleWeight : 0)
                + (HasPrefix(entry.TagWords, term) ? TagWeight : 0)
                + (HasPrefix(entry.BodyWords, term) ? BodyWeight : 0);
            if (score == 0)
            {
                return 0;
            }

            total += score;
        }

        return total;
    }

    private static bool HasPrefix(List<string> words, string term) =>
        words.Exists(w => w.StartsWith(term, StringComparison.Ordinal));

    /// <summary>Splits text into runs of letters, digits and the combining marks that follow them (original positions).</summary>
    private static List<(int Start, int Length)> Runs(string text)
    {
        var runs = new List<(int, int)>();
        var start = -1;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            var inside =
                Rune.IsLetterOrDigit(rune)
                || (
                    start >= 0
                    && category
                        is UnicodeCategory.NonSpacingMark
                            or UnicodeCategory.SpacingCombiningMark
                            or UnicodeCategory.EnclosingMark
                );
            if (inside && start < 0)
            {
                start = index;
            }
            else if (!inside && start >= 0)
            {
                runs.Add((start, index - start));
                start = -1;
            }

            index += rune.Utf16SequenceLength;
        }

        if (start >= 0)
        {
            runs.Add((start, index - start));
        }

        return runs;
    }

    /// <summary>The normalized words of a run: Unicode form KC, upper-case, split like a query.</summary>
    private static IEnumerable<string> RunWords(string run)
    {
        var normalized = run.Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        return Runs(normalized).Select(r => normalized.Substring(r.Start, r.Length));
    }

    private static List<string> Words(string text) =>
        [.. Runs(text).SelectMany(r => RunWords(text.Substring(r.Start, r.Length)))];

    private static List<SearchSnippetPart> Snippet(string body, IReadOnlyList<string> terms)
    {
        var runs = Runs(body);
        var matches = runs.Where(r =>
                RunWords(body.Substring(r.Start, r.Length))
                    .Any(w => terms.Any(t => w.StartsWith(t, StringComparison.Ordinal)))
            )
            .ToList();
        if (matches.Count == 0)
        {
            return [];
        }

        var start = Math.Max(0, matches[0].Start - SnippetLead);
        if (start > 0 && char.IsLowSurrogate(body[start]))
        {
            start++;
        }

        var end = Math.Min(body.Length, start + SearchLimits.MaxSnippetLength);
        if (end < body.Length && char.IsHighSurrogate(body[end - 1]))
        {
            end--;
        }

        var parts = new List<SearchSnippetPart>();
        var position = start;
        foreach (var (matchStart, length) in matches)
        {
            var from = Math.Max(matchStart, start);
            var to = Math.Min(matchStart + length, end);
            if (to <= from)
            {
                continue;
            }

            if (from > position)
            {
                parts.Add(new SearchSnippetPart(body[position..from], false));
            }

            parts.Add(new SearchSnippetPart(body[from..to], true));
            position = to;
        }

        if (position < end)
        {
            parts.Add(new SearchSnippetPart(body[position..end], false));
        }

        return parts;
    }

    private sealed class Entry
    {
        internal Entry(SearchDocument document)
        {
            Document = document;
            Body = Cut(document.Body, SearchLimits.MaxBodyLength);
            TitleWords = Words(Cut(document.Title, SearchLimits.MaxTitleLength));
            TagWords =
            [
                .. document.Tags.Take(SearchLimits.MaxTags).SelectMany(t => Words(Cut(t, SearchLimits.MaxTagLength))),
            ];
            BodyWords = Words(Body);
        }

        private static string Cut(string text, int max)
        {
            if (text.Length <= max)
            {
                return text;
            }

            return char.IsHighSurrogate(text[max - 1]) ? text[..(max - 1)] : text[..max];
        }

        internal SearchDocument Document { get; }

        internal string Body { get; }

        internal List<string> TitleWords { get; }

        internal List<string> TagWords { get; }

        internal List<string> BodyWords { get; }
    }
}
