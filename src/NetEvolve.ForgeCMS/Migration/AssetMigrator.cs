namespace NetEvolve.ForgeCMS.Migration;

using System.Security.Cryptography;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>Copies the assets of one <see cref="IAssetStore"/> into another.</summary>
public static class AssetMigrator
{
    private const int PageSize = 100;

    /// <summary>
    /// Copies every asset. An asset that exists in the target with an equal hash (media type and bytes) is skipped;
    /// one that differs is reported and never overwritten. Store versions are not copied, the target assigns its own.
    /// After the copy every asset is read back from the target and its hash compared.
    /// </summary>
    /// <param name="source">The store to read from.</param>
    /// <param name="target">The store to write to.</param>
    /// <param name="dryRun">When <see langword="true"/>, nothing is written; the report states what would happen.</param>
    /// <param name="ct">The cancellation token; it is checked before every asset.</param>
    /// <param name="progress">Receives one report per source asset, in order, or <see langword="null"/> for none.</param>
    /// <returns>The report. An asset that cannot be copied is listed and the copy continues.</returns>
    public static async ValueTask<MigrationReport> CopyAsync(
        IAssetStore source,
        IAssetStore target,
        bool dryRun,
        CancellationToken ct,
        IProgress<MigrationProgress>? progress = null
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        int sourceCount = 0,
            copied = 0,
            skipped = 0,
            failed = 0;
        var mismatches = new List<string>();

        for (var page = 1; ; page++)
        {
            var result = await source.ListAsync(new AssetQuery(PageSize, Page: page), ct).ConfigureAwait(false);
            foreach (var info in result.Items)
            {
                ct.ThrowIfCancellationRequested();
                sourceCount++;
                progress?.Report(new MigrationProgress(sourceCount, result.TotalCount, info.Path.Value));
                try
                {
                    var from = await source.GetAsync(info.Path, ct).ConfigureAwait(false);
                    if (from is null)
                    {
                        mismatches.Add(info.Path.Value);
                        continue;
                    }

                    var existing = await target.GetAsync(info.Path, ct).ConfigureAwait(false);
                    if (existing is not null)
                    {
                        if (
                            await HashAsync(existing, ct).ConfigureAwait(false)
                            == await HashAsync(from, ct).ConfigureAwait(false)
                        )
                        {
                            skipped++;
                        }
                        else
                        {
                            mismatches.Add(info.Path.Value);
                        }

                        continue;
                    }

                    if (dryRun)
                    {
                        copied++;
                        continue;
                    }

                    var content = await from.OpenReadAsync(ct).ConfigureAwait(false);
                    await using (content.ConfigureAwait(false))
                    {
                        _ = await target
                            .SaveAsync(info.Path, content, info.ContentType, null, ct)
                            .ConfigureAwait(false);
                    }

                    copied++;
                    var written = await target.GetAsync(info.Path, ct).ConfigureAwait(false);
                    if (
                        written is null
                        || await HashAsync(written, ct).ConfigureAwait(false)
                            != await HashAsync(from, ct).ConfigureAwait(false)
                    )
                    {
                        mismatches.Add(info.Path.Value);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    // The path only: store exceptions can carry connection data.
                    failed++;
                    mismatches.Add(info.Path.Value);
                }
            }

            if (page * PageSize >= result.TotalCount)
            {
                break;
            }
        }

        var targetCount = (await target.ListAsync(new AssetQuery(1), ct).ConfigureAwait(false)).TotalCount;
        // The failed assets are listed already.
        if (!dryRun && targetCount < sourceCount - failed)
        {
            mismatches.Add("(count)");
        }

        return new MigrationReport(dryRun, sourceCount, copied, skipped, targetCount, mismatches);
    }

    private static async ValueTask<string> HashAsync(AssetHandle handle, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var stream = await handle.OpenReadAsync(ct).ConfigureAwait(false);
        await using var _ = stream.ConfigureAwait(false);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return handle.Info.ContentType + ":" + Convert.ToHexString(hash);
    }
}
