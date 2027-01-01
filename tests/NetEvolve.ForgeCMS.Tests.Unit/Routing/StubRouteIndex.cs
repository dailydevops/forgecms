namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A route index that answers exactly what a test registered.</summary>
internal sealed class StubRouteIndex : IContentRouteIndex
{
    internal Dictionary<string, RouteResolution> Routes { get; } = new(StringComparer.Ordinal);

    internal List<LanguageVersion> Versions { get; } = [];

    internal List<string> Asked { get; } = [];

    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Asked.Add(requestPath);
        return ValueTask.FromResult(Routes.GetValueOrDefault(requestPath) ?? RouteNotFound.Instance);
    }

    public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<LanguageVersion>>(Versions);

    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<ListedItems> GetListedItemsAsync(
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<TermListing?> GetTermItemsAsync(
        TermKind kind,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<string?> GetLocalizedOverviewAddressAsync(
        string collection,
        string language,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<ListedItems> GetLocalizedListedItemsAsync(
        string collection,
        string language,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<TermListing?> GetLocalizedTermItemsAsync(
        TermKind kind,
        string language,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(
        TermKind kind,
        string language,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
        string language,
        string id,
        int page,
        int pageSize,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(string language, CancellationToken ct) =>
        throw new NotSupportedException();

    public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask RefreshAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}
