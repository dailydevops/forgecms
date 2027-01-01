namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Counts the calls of an <see cref="IContentRouteIndex"/> and can replace what it resolves.</summary>
internal sealed class CountingRouteIndex(IContentRouteIndex inner) : IContentRouteIndex
{
    private readonly Dictionary<string, RouteResolution> _overrides = new(StringComparer.Ordinal);
    private int _calls;
    private int _termCalls;

    private readonly TaskCompletionSource _firstEvaluation = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completes when the first re-evaluation (the scheduler's, at start) has ended. The in-memory index rebuilds its
    /// state in place then, which is not safe against concurrent reads, so a request must not overlap it.
    /// </summary>
    internal Task WaitForFirstEvaluationAsync(CancellationToken ct) => _firstEvaluation.Task.WaitAsync(ct);

    internal int Calls => Volatile.Read(ref _calls);

    /// <summary>Gets the number of term listing calls, kept apart from <see cref="Calls"/>.</summary>
    internal int TermCalls => Volatile.Read(ref _termCalls);

    /// <summary>Gets or sets a function that changes what <see cref="GetListedItemsAsync"/> answers, for races the in-memory index never produces.</summary>
    internal Func<ListedItems, ListedItems>? ChangeListed { get; set; }

    /// <summary>Gets or sets a function that changes what <see cref="GetTermItemsAsync"/> answers, for counts that change after the seed.</summary>
    internal Func<TermListing?, TermListing?>? ChangeTermItems { get; set; }

    /// <summary>Makes the index answer a path with a fixed result, for results the in-memory index never produces.</summary>
    internal void Override(string path, RouteResolution resolution) => _overrides[path] = resolution;

    /// <summary>Gets or sets an exception that <see cref="ResolveAsync"/> throws, for an index that fails.</summary>
    internal Exception? ResolveFailure { get; set; }

    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ResolveFailure is { } failure)
        {
            throw failure;
        }

        _ = Interlocked.Increment(ref _calls);
        return _overrides.TryGetValue(requestPath, out var fixedResult)
            ? ValueTask.FromResult(fixedResult)
            : inner.ResolveAsync(requestPath, ct);
    }

    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        return inner.GetAddressAsync(path, ct);
    }

    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        return inner.GetOverviewAddressAsync(collection, ct);
    }

    public async ValueTask<ListedItems> GetListedItemsAsync(
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var listed = await inner.GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);
        return ChangeListed?.Invoke(listed) ?? listed;
    }

    public ValueTask<string?> GetLocalizedOverviewAddressAsync(
        string collection,
        string language,
        CancellationToken ct
    ) => inner.GetLocalizedOverviewAddressAsync(collection, language, ct);

    public ValueTask<ListedItems> GetLocalizedListedItemsAsync(
        string collection,
        string language,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    ) => inner.GetLocalizedListedItemsAsync(collection, language, folder, sort, page, pageSize, ct);

    public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct) =>
        inner.GetLanguageVersionsAsync(address, ct);

    public ValueTask<TermListing?> GetLocalizedTermItemsAsync(
        TermKind kind,
        string language,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    ) => inner.GetLocalizedTermItemsAsync(kind, language, slug, page, pageSize, ct);

    public ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(
        TermKind kind,
        string language,
        CancellationToken ct
    ) => inner.GetLocalizedTermsAsync(kind, language, ct);

    public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct) =>
        inner.GetAuthorItemsAsync(id, page, pageSize, ct);

    public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct) => inner.GetAuthorsAsync(ct);

    public ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
        string language,
        string id,
        int page,
        int pageSize,
        CancellationToken ct
    ) => inner.GetLocalizedAuthorItemsAsync(language, id, page, pageSize, ct);

    public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(string language, CancellationToken ct) =>
        inner.GetLocalizedAuthorsAsync(language, ct);

    public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.ValidatePermalinkAsync(path, permalink, ct);
    }

    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetProspectiveAddressAsync(path, permalink, ct);
    }

    public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetProspectiveCollisionsAsync(path, permalink, ct);
    }

    public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetProspectiveUnmovedFilesAsync(path, permalink, ct);
    }

    public async ValueTask<TermListing?> GetTermItemsAsync(
        TermKind kind,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _termCalls);
        var listing = await inner.GetTermItemsAsync(kind, slug, page, pageSize, ct);
        return ChangeTermItems is { } change ? change(listing) : listing;
    }

    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _termCalls);
        return inner.GetTermsAsync(kind, ct);
    }

    public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetAliasesAsync(ct);
    }

    public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EvaluateAsync(at, cancellationToken);
    }

    private async ValueTask<ReEvaluation> EvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await inner.ReEvaluateAsync(at, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _firstEvaluation.TrySetResult();
        }
    }

    public ValueTask RefreshAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return inner.RefreshAsync(cancellationToken);
    }
}
