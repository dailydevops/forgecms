namespace NetEvolve.ForgeCMS.Search;

using System.Globalization;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>
/// The in-memory inverted index of the core. Every word of title, tags and body points to the documents that contain it
/// and to the fields it occurs in; the sorted word list answers a word prefix as a range. A query intersects the
/// documents of its terms, scores them by field weight, and ranks the first <see cref="SearchLimits.MaxCandidates"/>
/// in ordinal path order (the rules are in the XML comments of <see cref="ISearchIndex"/>). One lock guards the data;
/// <see cref="ReplaceAllAsync"/> builds the new data outside of it and swaps.
/// </summary>
internal sealed class InvertedSearchIndex : ISearchIndex
{
    private const int TitleWeight = 4;
    private const int TagWeight = 2;
    private const int BodyWeight = 1;
    private const int SnippetLead = 60;

    private readonly Lock _gate = new();
    private Data _data = new();
    private SearchIndexState _state = SearchIndexState.Building;

    [Flags]
    private enum Fields
    {
        None = 0,
        Title = 1,
        Tag = 2,
        Body = 4,
    }

    public ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        List<(Doc Doc, int Score, int BodyStart)> candidates;
        SearchIndexState state;
        lock (_gate)
        {
            state = _state;
            candidates = _data.Match(query.Terms);
        }

        var hits = candidates
            .OrderByDescending(c => c.Score)
            .ThenByDescending(c => c.Doc.Date.HasValue)
            .ThenByDescending(c => c.Doc.Date?.UtcDateTime)
            .ThenBy(c => c.Doc.Path.Value, StringComparer.Ordinal)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(c => new SearchHit(
                c.Doc.Path,
                c.Doc.Title,
                Snippet(c.Doc.Body, c.BodyStart, query.Terms),
                c.Doc.Date
            ))
            .ToList();

        return ValueTask.FromResult(new SearchResult(hits, candidates.Count, state));
    }

    public ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        var doc = new Doc(document);
        lock (_gate)
        {
            _ = _data.Add(doc);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _data.Remove(path.Value);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();

        var fresh = new Data();
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = fresh.Add(new Doc(document));
        }

        lock (_gate)
        {
            _data = fresh;
            _state = SearchIndexState.Ready;
        }

        return ValueTask.CompletedTask;
    }

    private static int Weight(Fields fields) =>
        (fields.HasFlag(Fields.Title) ? TitleWeight : 0)
        + (fields.HasFlag(Fields.Tag) ? TagWeight : 0)
        + (fields.HasFlag(Fields.Body) ? BodyWeight : 0);

    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        return char.IsHighSurrogate(text[max - 1]) ? text[..(max - 1)] : text[..max];
    }

    /// <summary>
    /// Splits text from <paramref name="index"/> on into runs of letters, digits and the combining marks that follow them
    /// (original positions), one at a time.
    /// </summary>
    private static IEnumerable<(int Start, int Length)> Runs(string text, int index = 0)
    {
        var start = -1;
        while (index < text.Length)
        {
            _ = Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var consumed);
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
                yield return (start, index - start);
                start = -1;
            }

            index += consumed;
        }

        if (start >= 0)
        {
            yield return (start, index - start);
        }
    }

    // The normalized words of a run: Unicode form KC, upper-case, split like a query.
    private static IEnumerable<string> RunWords(string run)
    {
        var normalized = run.Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        return Runs(normalized).Select(r => normalized.Substring(r.Start, r.Length));
    }

    // firstMatch is the position of the first matching word, known from the index, so only the window is read.
    private static List<SearchSnippetPart> Snippet(string body, int firstMatch, IReadOnlyList<string> terms)
    {
        if (firstMatch == Occurrence.NotInBody)
        {
            return [];
        }

        var start = Math.Max(0, firstMatch - SnippetLead);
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
        foreach (var (matchStart, length) in Runs(body, firstMatch))
        {
            if (matchStart >= end)
            {
                break;
            }

            if (
                !RunWords(body.Substring(matchStart, length))
                    .Any(w => terms.Any(t => w.StartsWith(t, StringComparison.Ordinal)))
            )
            {
                continue;
            }

            var from = Math.Max(matchStart, start);
            var to = Math.Min(matchStart + length, end);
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

    // The fields a word occurs in, and where the first body word containing it starts.
    private readonly record struct Occurrence(Fields Fields, int BodyStart)
    {
        internal const int NotInBody = int.MaxValue;

        internal static Occurrence None => new(Fields.None, NotInBody);

        internal Occurrence Merge(Occurrence other) => new(Fields | other.Fields, Math.Min(BodyStart, other.BodyStart));
    }

    private sealed class Doc
    {
        internal Doc(SearchDocument document)
        {
            Path = document.Path;
            Date = document.Date;
            Title = Cut(document.Title, SearchLimits.MaxTitleLength);
            Body = Cut(document.Body, SearchLimits.MaxBodyLength);
            var words = new Dictionary<string, Occurrence>(StringComparer.Ordinal);
            void Add(string text, Fields field)
            {
                foreach (var (start, length) in Runs(text))
                {
                    var found = new Occurrence(field, field == Fields.Body ? start : Occurrence.NotInBody);
                    foreach (var word in RunWords(text.Substring(start, length)))
                    {
                        words[word] = words.GetValueOrDefault(word, Occurrence.None).Merge(found);
                    }
                }
            }

            Add(Title, Fields.Title);
            foreach (var tag in document.Tags.Take(SearchLimits.MaxTags))
            {
                Add(Cut(tag, SearchLimits.MaxTagLength), Fields.Tag);
            }

            Add(Body, Fields.Body);
            WordFields = words;
        }

        internal ContentPath Path { get; }

        internal string Title { get; }

        internal string Body { get; }

        internal DateTimeOffset? Date { get; }

        internal Dictionary<string, Occurrence> WordFields { get; }
    }

    // Documents by path, words in order, and for every word the documents and fields it occurs in.
    private sealed class Data
    {
        private readonly Dictionary<string, Doc> _docs = new(StringComparer.Ordinal);
        private readonly SortedSet<string> _words = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, Occurrence>> _postings = new(StringComparer.Ordinal);

        // False when the path is new and the index is full: the document is ignored.
        internal bool Add(Doc doc)
        {
            var path = doc.Path.Value;
            if (_docs.ContainsKey(path))
            {
                Remove(path);
            }
            else if (_docs.Count >= SearchLimits.MaxDocuments)
            {
                return false;
            }

            _docs[path] = doc;
            foreach (var (word, fields) in doc.WordFields)
            {
                if (!_postings.TryGetValue(word, out var posting))
                {
                    posting = new Dictionary<string, Occurrence>(StringComparer.Ordinal);
                    _postings[word] = posting;
                    _ = _words.Add(word);
                }

                posting[path] = fields;
            }

            return true;
        }

        internal void Remove(string path)
        {
            if (!_docs.Remove(path, out var doc))
            {
                return;
            }

            foreach (var word in doc.WordFields.Keys)
            {
                var posting = _postings[word];
                _ = posting.Remove(path);
                if (posting.Count == 0)
                {
                    _ = _postings.Remove(word);
                    _ = _words.Remove(word);
                }
            }
        }

        private (Doc Doc, int Score, int BodyStart) Candidate(string path, List<Dictionary<string, Occurrence>> perTerm)
        {
            var score = 0;
            var bodyStart = Occurrence.NotInBody;
            foreach (var found in perTerm)
            {
                var occurrence = found[path];
                score += Weight(occurrence.Fields);
                bodyStart = Math.Min(bodyStart, occurrence.BodyStart);
            }

            return (_docs[path], score, bodyStart);
        }

        // Documents that match every term, with their score, the first MaxCandidates in ordinal path order.
        internal List<(Doc Doc, int Score, int BodyStart)> Match(IReadOnlyList<string> terms)
        {
            var perTerm = new List<Dictionary<string, Occurrence>>(terms.Count);
            foreach (var term in terms)
            {
                var fields = new Dictionary<string, Occurrence>(StringComparer.Ordinal);
                // \uFFFF is no letter or digit, so no word is greater than the prefix plus this character.
                foreach (var word in _words.GetViewBetween(term, term + '\uFFFF'))
                {
                    if (!word.StartsWith(term, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (var (path, found) in _postings[word])
                    {
                        fields[path] = fields.GetValueOrDefault(path, Occurrence.None).Merge(found);
                    }
                }

                if (fields.Count == 0)
                {
                    return [];
                }

                perTerm.Add(fields);
            }

            var paths = perTerm[0]
                .Keys.Where(p => perTerm.All(f => f.ContainsKey(p)))
                .Order(StringComparer.Ordinal)
                .Take(SearchLimits.MaxCandidates);
            return [.. paths.Select(p => Candidate(p, perTerm))];
        }
    }
}
