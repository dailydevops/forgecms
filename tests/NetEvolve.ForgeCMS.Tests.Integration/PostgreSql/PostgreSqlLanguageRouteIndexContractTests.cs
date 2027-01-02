namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;

/// <summary>Runs the language rules of <see cref="IContentRouteIndex"/> against the PostgreSQL route index.</summary>
[InheritsTests]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlLanguageRouteIndexContractTests(PostgreSqlFixture postgres)
    : LanguageRouteIndexContractTests,
        IAsyncDisposable
{
    private readonly PostgreSqlRouteSeed _seed = new();

    /// <inheritdoc/>
    protected override ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        IReadOnlyList<SiteLanguage> languages,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(languages);
        return _seed.CreateAsync(postgres, collections, files, ReservedPrefixSet.Default, languages, ct);
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<(string Code, string File)>? WarningsOf(IContentRouteIndex index) =>
        [
            .. _seed
                .Hosts[index]
                .GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Select(e => (e.Code, e.SourcePath)),
        ];

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _seed.DisposeAsync();
}
