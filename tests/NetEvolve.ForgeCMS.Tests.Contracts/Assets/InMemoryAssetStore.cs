namespace NetEvolve.ForgeCMS.Tests.Contracts.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Thread-safe in-memory <see cref="IAssetStore"/> for tests. Versions are random GUID tokens.
/// Listing is ordered by path (ordinal ascending).
/// </summary>
public sealed class InMemoryAssetStore : IAssetStore
{
    private readonly Dictionary<AssetPath, (AssetInfo Info, byte[] Bytes)> _assets = [];
    private readonly Lock _gate = new();

    /// <inheritdoc/>
    public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        ArgumentException.ThrowIfNullOrEmpty(path.Value, nameof(path));

        lock (_gate)
        {
            if (!_assets.TryGetValue(path, out var stored))
            {
                return ValueTask.FromResult<AssetHandle?>(null);
            }

            var bytes = stored.Bytes;
            return ValueTask.FromResult<AssetHandle?>(
                new AssetHandle(stored.Info, _ => ValueTask.FromResult<Stream>(new MemoryStream(bytes, false)))
            );
        }
    }

    /// <inheritdoc/>
    public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(query);

        List<AssetInfo> matches;
        lock (_gate)
        {
            matches =
            [
                .. _assets
                    .Values.Select(a => a.Info)
                    .Where(i =>
                        (
                            query.PathPrefix is null
                            || i.Path.Value.StartsWith(query.PathPrefix, StringComparison.Ordinal)
                        )
                        && (
                            query.ContentType is null
                            || string.Equals(i.ContentType, query.ContentType, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    .OrderBy(i => i.Path.Value, StringComparer.Ordinal),
            ];
        }

        var items = matches.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return ValueTask.FromResult(new PagedResult<AssetInfo>(items, matches.Count, query.Page, query.PageSize));
    }

    /// <inheritdoc/>
    public async ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        ArgumentException.ThrowIfNullOrEmpty(path.Value, nameof(path));
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();

        lock (_gate)
        {
            if (!_assets.TryGetValue(path, out var stored))
            {
                if (expectedVersion is not null)
                {
                    throw new AssetNotFoundException(path);
                }
            }
            else if (stored.Info.Version != expectedVersion)
            {
                throw new AssetConflictException(path);
            }

            var info = new AssetInfo
            {
                Id = stored.Info?.Id ?? AssetId.New(),
                Path = path,
                ContentType = contentType,
                Length = bytes.LongLength,
                Version = new AssetVersion(Guid.NewGuid().ToString("N")),
                LastModified = DateTimeOffset.UtcNow,
            };
            _assets[path] = (info, bytes);
            return info;
        }
    }

    /// <inheritdoc/>
    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        ArgumentException.ThrowIfNullOrEmpty(path.Value, nameof(path));

        lock (_gate)
        {
            if (!_assets.TryGetValue(path, out var stored))
            {
                throw new AssetNotFoundException(path);
            }

            if (stored.Info.Version != expectedVersion)
            {
                throw new AssetConflictException(path);
            }

            _ = _assets.Remove(path);
            return ValueTask.CompletedTask;
        }
    }
}
