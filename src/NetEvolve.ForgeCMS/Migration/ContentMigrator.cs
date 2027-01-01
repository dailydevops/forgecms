namespace NetEvolve.ForgeCMS.Migration;

using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>Copies the content of one <see cref="IContentStore"/> into another.</summary>
public static class ContentMigrator
{
    private const int PageSize = 100;

    /// <summary>
    /// Copies every item, drafts included, of the given collections. An item that exists in the target with an equal
    /// <see cref="Hash"/> is skipped; one that differs is reported and never overwritten. Store versions are not
    /// copied, the target assigns its own. After the copy every item is read back from the target and its hash compared.
    /// Every source item is read through <see cref="IContentStore.GetAsync"/>; one that is listed but cannot be read is
    /// reported and not copied.
    /// </summary>
    /// <param name="source">The store to read from.</param>
    /// <param name="target">The store to write to.</param>
    /// <param name="collections">The collections to copy; a store cannot list them.</param>
    /// <param name="dryRun">When <see langword="true"/>, nothing is written; the report states what would happen.</param>
    /// <param name="ct">The cancellation token; it is checked before every item.</param>
    /// <param name="progress">Receives one report per source item, in order, or <see langword="null"/> for none.</param>
    /// <returns>The report. An item that cannot be copied is listed and the copy continues.</returns>
    public static ValueTask<MigrationReport> CopyAsync(
        IContentStore source,
        IContentStore target,
        IReadOnlyCollection<string> collections,
        bool dryRun,
        CancellationToken ct,
        IProgress<MigrationProgress>? progress = null
    ) => CopyAsync(source, target, collections, dryRun, null, progress, ct);

    // With a check: a new item it names a problem for is not written, in a dry run as in a real one.
    internal static async ValueTask<MigrationReport> CopyAsync(
        IContentStore source,
        IContentStore target,
        IReadOnlyCollection<string> collections,
        bool dryRun,
        Func<ContentItem, string?>? check,
        IProgress<MigrationProgress>? progress,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(collections);

        int sourceCount = 0,
            copied = 0,
            skipped = 0,
            failed = 0,
            targetCount = 0;
        var mismatches = new List<string>();
        int? total = null;
        if (progress is not null)
        {
            total = 0;
            foreach (var collection in collections)
            {
                total += (
                    await source
                        .QueryAsync(new ContentQuery(collection, 1, IncludeDrafts: true), ct)
                        .ConfigureAwait(false)
                ).TotalCount;
            }
        }

        foreach (var collection in collections)
        {
            for (var page = 1; ; page++)
            {
                var result = await source
                    .QueryAsync(new ContentQuery(collection, PageSize, IncludeDrafts: true, Page: page), ct)
                    .ConfigureAwait(false);
                foreach (var listed in result.Items)
                {
                    ct.ThrowIfCancellationRequested();
                    sourceCount++;
                    progress?.Report(new MigrationProgress(sourceCount, total, listed.Path.Value));

                    try
                    {
                        // A query may leave out the body (flat-file store): only the item read on its own is complete.
                        var item = await source.GetAsync(listed.Path, ct).ConfigureAwait(false);
                        if (item is null)
                        {
                            mismatches.Add(listed.Path.Value);
                            continue;
                        }

                        var existing = await target.GetAsync(item.Path, ct).ConfigureAwait(false);
                        if (existing is not null)
                        {
                            if (Hash(existing) == Hash(item))
                            {
                                skipped++;
                            }
                            else
                            {
                                mismatches.Add(item.Path.Value);
                            }

                            continue;
                        }

                        if (check?.Invoke(item) is not null)
                        {
                            failed++;
                            mismatches.Add(item.Path.Value);
                            continue;
                        }

                        if (!dryRun)
                        {
                            _ = await target.SaveAsync(item with { Version = null }, null, ct).ConfigureAwait(false);
                        }

                        copied++;
                        if (dryRun)
                        {
                            continue;
                        }

                        var written = await target.GetAsync(item.Path, ct).ConfigureAwait(false);
                        if (written is null || Hash(written) != Hash(item))
                        {
                            mismatches.Add(item.Path.Value);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                    {
                        // The path only: store exceptions can carry connection data.
                        failed++;
                        mismatches.Add(listed.Path.Value);
                    }
                }

                if (page * PageSize >= result.TotalCount)
                {
                    break;
                }
            }

            targetCount += (
                await target.QueryAsync(new ContentQuery(collection, 1, IncludeDrafts: true), ct).ConfigureAwait(false)
            ).TotalCount;
        }

        // The failed items are listed already.
        if (!dryRun && targetCount < sourceCount - failed)
        {
            mismatches.Add("(count)");
        }

        return new MigrationReport(dryRun, sourceCount, copied, skipped, targetCount, mismatches);
    }

    /// <summary>
    /// Computes the content hash of an item: SHA-256 over all fields except <see cref="ContentItem.Version"/>, which
    /// is store specific. Metadata is hashed in key order, so two stores that keep the same metadata agree.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The hash as upper-case hex.</returns>
    public static string Hash(ContentItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var text = new StringBuilder()
            .Append(item.Id.ToString())
            .Append('\n')
            .Append(item.Collection)
            .Append('\n')
            .Append(item.Path.Value)
            .Append('\n')
            .Append(item.Title)
            .Append('\n')
            .Append(item.Date?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))
            .Append('\n')
            .Append(item.Draft)
            .Append('\n')
            .Append(item.Order)
            .Append('\n')
            .Append(item.OwnerId)
            .Append('\n')
            .Append(item.Language)
            .Append('\n')
            .Append(item.Body)
            .Append('\n');
        Canonical(text, item.Metadata);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    // One serialization of metadata for every comparison: lists and maps by content, in a fixed key order.
    internal static string Canonical(IReadOnlyDictionary<string, object?> metadata)
    {
        var text = new StringBuilder();
        Canonical(text, metadata);
        return text.ToString();
    }

    private static void Canonical(StringBuilder text, object? value)
    {
        switch (value)
        {
            case null:
                _ = text.Append("null");
                break;
            case string s:
                _ = text.Append('"')
                    .Append(
                        s.Replace("\\", "\\\\", StringComparison.Ordinal)
                            .Replace("\"", "\\\"", StringComparison.Ordinal)
                    )
                    .Append('"');
                break;
            case bool b:
                _ = text.Append(b ? "true" : "false");
                break;
            case DateTimeOffset o:
                _ = text.Append(o.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
                break;
            case DateTime d:
                _ = text.Append(d.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                break;
            case IDictionary<string, object?> map:
                _ = text.Append('{');
                foreach (var pair in map.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    Canonical(text, pair.Key);
                    _ = text.Append(':');
                    Canonical(text, pair.Value);
                    _ = text.Append(',');
                }

                _ = text.Append('}');
                break;
            case IReadOnlyDictionary<string, object?> map:
                Canonical(text, map.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
                break;
            case IEnumerable list:
                _ = text.Append('[');
                foreach (var entry in list)
                {
                    Canonical(text, entry);
                    _ = text.Append(',');
                }

                _ = text.Append(']');
                break;
            case IFormattable f:
                _ = text.Append(f.ToString(null, CultureInfo.InvariantCulture));
                break;
            default:
                _ = text.Append(value);
                break;
        }
    }
}
