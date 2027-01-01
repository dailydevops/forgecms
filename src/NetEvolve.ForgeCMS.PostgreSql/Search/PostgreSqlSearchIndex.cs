namespace NetEvolve.ForgeCMS.PostgreSql.Search;

using System.Globalization;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;
using Npgsql;
using NpgsqlTypes;

/// <summary>PostgreSQL implementation of <see cref="ISearchIndex"/> on a weighted <c>tsvector</c> column.</summary>
/// <remarks>
/// <para>
/// The words are produced in .NET by the rules of <see cref="ISearchIndex"/> (letters and digits, Unicode form KC, upper-case)
/// and written as the lexemes of a <c>tsvector</c> (title weight A, tags B, body C), so the stored vector is maintained on
/// every write and matching follows the contract exactly. A language-specific text search configuration (stemming, stop words) is
/// deliberately not used: it would change which words match. A query is a <c>tsquery</c> of prefix lexemes (<c>'TERM':*</c>)
/// and is answered through a GIN index; the score is the sum per term of 4 (title), 2 (tag) and 1 (body).
/// </para>
/// <para>
/// Title and body are stored as <c>bytea</c> because the plain text may contain a NUL character. Every write is one transaction
/// that first takes an advisory lock, so the document limit and a concurrent <see cref="ReplaceAllAsync"/> are race-free.
/// The state is kept per instance: it becomes <see cref="SearchIndexState.Ready"/> when <see cref="ReplaceAllAsync"/> completes
/// (the core always calls it at start), whatever the table already holds.
/// </para>
/// <para>
/// A <c>tsvector</c> holds at most 1 MiB. The distinct words of a document are added title first, then tags, then body, until
/// about 1,000,000 bytes are reached; the further words are not indexed (only a body of very many distinct words is affected).
/// A word is cut at <see cref="SearchLimits.MaxTermLength"/> characters, which no query term exceeds.
/// </para>
/// </remarks>
public sealed class PostgreSqlSearchIndex : ISearchIndex
{
    private const long WriteLock = 77012346;
    private const int MaxVectorBytes = 1_000_000;
    private const int SnippetLead = 60;
    private const int ChunkSize = 500;
    private const string Upsert = """
        INSERT INTO search_document (path, title, body, date, tsv)
        SELECT $1, $2, $3, $4, $5::tsvector
        WHERE EXISTS (SELECT 1 FROM search_document WHERE path = $1)
            OR (SELECT count(*) FROM search_document) < $6
        ON CONFLICT (path) DO UPDATE SET title = excluded.title, body = excluded.body, date = excluded.date, tsv = excluded.tsv
        """;

    private readonly NpgsqlDataSource _dataSource;
    private volatile bool _ready;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlSearchIndex"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    public PostgreSqlSearchIndex(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
    }

    /// <inheritdoc/>
    public async ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var state = _ready ? SearchIndexState.Ready : SearchIndexState.Building;
        var terms = query.Terms;
        var score = string.Join(
            " + ",
            terms.Select(
                (_, i) =>
                    $"((tsv @@ (${i + 4} || ':*A')::tsquery)::int * 4 + (tsv @@ (${i + 4} || ':*B')::tsquery)::int * 2 + (tsv @@ (${i + 4} || ':*C')::tsquery)::int)"
            )
        );
        var sql = $"""
            WITH candidate AS (
                SELECT path, date, tsv FROM search_document WHERE tsv @@ $1::tsquery ORDER BY path LIMIT {SearchLimits.MaxCandidates}
            ),
            scored AS (SELECT path, date, {score} AS score FROM candidate),
            total AS (SELECT count(*) AS n FROM scored),
            page AS (
                SELECT row_number() OVER (ORDER BY s.score DESC, s.date DESC NULLS LAST, s.path) AS rank, s.path, d.title, d.body, s.date
                FROM (SELECT * FROM scored ORDER BY score DESC, date DESC NULLS LAST, path OFFSET $2 LIMIT $3) s
                JOIN search_document d ON d.path = s.path
            )
            SELECT total.n, page.path, page.title, page.body, page.date
            FROM total LEFT JOIN page ON true
            ORDER BY page.rank
            """;

        using var command = _dataSource.CreateCommand(sql);
        _ = command.Parameters.Add(
            new NpgsqlParameter { Value = string.Join(" & ", terms.Select(t => Lexeme(t) + ":*")) }
        );
        _ = command.Parameters.Add(new NpgsqlParameter { Value = (query.Page - 1) * query.PageSize });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = query.PageSize });
        foreach (var term in terms)
        {
            _ = command.Parameters.Add(new NpgsqlParameter { Value = Lexeme(term) });
        }

        var hits = new List<SearchHit>();
        var total = 0;
        using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            total = (int)reader.GetInt64(0);
            if (await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var body = Encoding.UTF8.GetString((byte[])reader.GetValue(3));
            var date = await reader.GetFieldValueAsync<DateTime?>(4, cancellationToken).ConfigureAwait(false);
            hits.Add(
                new SearchHit(
                    new ContentPath(reader.GetString(1)),
                    Encoding.UTF8.GetString((byte[])reader.GetValue(2)),
                    Snippet(body, terms),
                    date is { } utc ? new DateTimeOffset(utc, TimeSpan.Zero) : null
                )
            );
        }

        return new SearchResult(hits, total, state);
    }

    /// <inheritdoc/>
    public async ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        var row = new Row(document);
        using var connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await LockAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        using var command = new NpgsqlCommand(Upsert, connection, transaction)
        {
            Parameters =
            {
                new NpgsqlParameter { Value = row.Path },
                new NpgsqlParameter { Value = row.Title },
                new NpgsqlParameter { Value = row.Body },
                new NpgsqlParameter
                {
                    NpgsqlDbType = NpgsqlDbType.TimestampTz,
                    Value = row.Date.HasValue ? row.Date.Value : DBNull.Value,
                },
                new NpgsqlParameter { Value = row.Vector },
                new NpgsqlParameter { Value = SearchLimits.MaxDocuments },
            },
        };
        _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await LockAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        using var command = new NpgsqlCommand("DELETE FROM search_document WHERE path = $1", connection, transaction)
        {
            Parameters = { new NpgsqlParameter { Value = path.Value } },
        };
        _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();

        // The later document of a path wins; paths beyond the limit are ignored.
        var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            if (rows.ContainsKey(document.Path.Value) || rows.Count < SearchLimits.MaxDocuments)
            {
                rows[document.Path.Value] = new Row(document);
            }
        }

        using var connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await LockAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        using (var delete = new NpgsqlCommand("DELETE FROM search_document", connection, transaction))
        {
            _ = await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var chunk in rows.Values.Chunk(ChunkSize))
        {
            using var insert = new NpgsqlCommand(
                "INSERT INTO search_document (path, title, body, date, tsv) "
                    + "SELECT p, t, b, d, v::tsvector FROM unnest($1::text[], $2::bytea[], $3::bytea[], $4::timestamptz[], $5::text[]) AS u(p, t, b, d, v)",
                connection,
                transaction
            )
            {
                Parameters =
                {
                    new NpgsqlParameter { Value = chunk.Select(r => r.Path).ToArray() },
                    new NpgsqlParameter { Value = chunk.Select(r => r.Title).ToArray() },
                    new NpgsqlParameter { Value = chunk.Select(r => r.Body).ToArray() },
                    new NpgsqlParameter { Value = chunk.Select(r => r.Date).ToArray() },
                    new NpgsqlParameter { Value = chunk.Select(r => r.Vector).ToArray() },
                },
            };
            _ = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _ready = true;
    }

    private static async Task LockAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock($1)", connection, transaction)
        {
            Parameters = { new NpgsqlParameter { Value = WriteLock } },
        };
        _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // A quoted tsquery or tsvector lexeme.
    private static string Lexeme(string word) =>
        "'" + word.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "''", StringComparison.Ordinal) + "'";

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

    private static IEnumerable<string> Words(string text) =>
        Runs(text).SelectMany(r => RunWords(text.Substring(r.Start, r.Length)));

    // An ASCII run is its own single word (normalization only upper-cases it), so it is compared without a copy.
    private static bool IsMatch(string body, int start, int length, IReadOnlyList<string> terms)
    {
        var run = body.AsSpan(start, length);
        if (!Ascii.IsValid(run))
        {
            return IsNormalizedMatch(run.ToString(), terms);
        }

        for (var i = 0; i < terms.Count; i++)
        {
            if (run.StartsWith(terms[i], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // Separate, so the closure over the terms is not allocated for ASCII runs.
    private static bool IsNormalizedMatch(string run, IReadOnlyList<string> terms) =>
        RunWords(run).Any(w => terms.Any(t => w.StartsWith(t, StringComparison.Ordinal)));

    // Reads the body up to the end of the window only.
    internal static List<SearchSnippetPart> Snippet(string body, IReadOnlyList<string> terms)
    {
        using var runs = Runs(body).GetEnumerator();
        var found = false;
        while (!found && runs.MoveNext())
        {
            found = IsMatch(body, runs.Current.Start, runs.Current.Length, terms);
        }

        if (!found)
        {
            return [];
        }

        var start = Math.Max(0, runs.Current.Start - SnippetLead);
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
        do
        {
            var (matchStart, length) = runs.Current;
            if (matchStart >= end)
            {
                break;
            }

            if (!IsMatch(body, matchStart, length, terms))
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
        } while (runs.MoveNext());

        if (position < end)
        {
            parts.Add(new SearchSnippetPart(body[position..end], false));
        }

        return parts;
    }

    // One document as it is stored.
    private sealed class Row
    {
        internal Row(SearchDocument document)
        {
            Path = document.Path.Value;
            Date = document.Date?.UtcDateTime;
            var title = Cut(document.Title, SearchLimits.MaxTitleLength);
            var body = Cut(document.Body, SearchLimits.MaxBodyLength);
            Title = Encoding.UTF8.GetBytes(title);
            Body = Encoding.UTF8.GetBytes(body);

            // Distinct words in priority order, each with one position per field (1 title, 2 tag, 3 body).
            var words = new Dictionary<string, (bool Title, bool Tag, bool Body)>(StringComparer.Ordinal);
            var size = 0;
            void Add(string text, int field)
            {
                foreach (var raw in Words(text))
                {
                    var word = Cut(raw, SearchLimits.MaxTermLength);
                    var known = words.TryGetValue(word, out var flags);
                    if (!known)
                    {
                        // Entry header, lexeme, quotes, positions; a conservative estimate of the stored size.
                        size += Encoding.UTF8.GetByteCount(word) + 16;
                        if (size > MaxVectorBytes)
                        {
                            return;
                        }
                    }

                    words[word] = field switch
                    {
                        1 => (true, flags.Tag, flags.Body),
                        2 => (flags.Title, true, flags.Body),
                        _ => (flags.Title, flags.Tag, true),
                    };
                }
            }

            Add(title, 1);
            foreach (var tag in document.Tags.Take(SearchLimits.MaxTags))
            {
                Add(Cut(tag, SearchLimits.MaxTagLength), 2);
            }

            Add(body, 3);
            var vector = new StringBuilder();
            foreach (var (word, (inTitle, inTag, inBody)) in words)
            {
                _ = vector.Append(Lexeme(word)).Append(':');
                var first = true;
                foreach (var (present, position) in new[] { (inTitle, "1A"), (inTag, "2B"), (inBody, "3C") })
                {
                    if (present)
                    {
                        _ = vector.Append(first ? "" : ",").Append(position);
                        first = false;
                    }
                }

                _ = vector.Append(' ');
            }

            Vector = vector.ToString();
        }

        internal string Path { get; }

        internal byte[] Title { get; }

        internal byte[] Body { get; }

        internal DateTime? Date { get; }

        internal string Vector { get; }
    }
}
