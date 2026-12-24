namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Wraps an index; <see cref="BeforeAddress"/> and <see cref="BeforeListed"/> may throw; <see cref="OverrideResolve"/> may replace a resolution.</summary>
internal sealed class WrappedIndex(IContentRouteIndex inner) : IContentRouteIndex
{
    internal Action<ContentPath>? BeforeAddress { get; set; }

    internal Action<ContentPath?>? BeforeListed { get; set; }

    internal Func<string, RouteResolution?>? OverrideResolve { get; set; }

    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OverrideResolve?.Invoke(requestPath) is { } forced)
        {
            return ValueTask.FromResult(forced);
        }

        return inner.ResolveAsync(requestPath, ct);
    }

    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        BeforeAddress?.Invoke(path);
        return inner.GetAddressAsync(path, ct);
    }

    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetOverviewAddressAsync(collection, ct);
    }

    public ValueTask<ListedItems> GetListedItemsAsync(
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        BeforeListed?.Invoke(folder);
        return inner.GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);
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

    public ValueTask<TermListing?> GetTermItemsAsync(
        TermKind kind,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetTermItemsAsync(kind, slug, page, pageSize, ct);
    }

    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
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
        return inner.ReEvaluateAsync(at, cancellationToken);
    }

    /// <summary>Gets or sets a hook that runs before every refresh and may throw.</summary>
    internal Action? BeforeRefresh { get; set; }

    public ValueTask RefreshAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BeforeRefresh?.Invoke();
        return inner.RefreshAsync(cancellationToken);
    }
}
