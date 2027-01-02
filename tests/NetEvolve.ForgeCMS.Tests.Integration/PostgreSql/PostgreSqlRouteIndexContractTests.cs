namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;

/// <summary>Runs the <see cref="IContentRouteIndex"/> contract against the PostgreSQL route index.</summary>
[InheritsTests]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlRouteIndexContractTests(PostgreSqlFixture postgres)
    : RouteIndexContractTests,
        IAsyncDisposable
{
    private readonly PostgreSqlRouteSeed _seed = new();

    /// <inheritdoc/>
    protected override ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        ReservedPrefixSet reserved,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(files);
        return _seed.CreateAsync(postgres, collections, files, reserved, [], ct);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _seed.DisposeAsync();
}
