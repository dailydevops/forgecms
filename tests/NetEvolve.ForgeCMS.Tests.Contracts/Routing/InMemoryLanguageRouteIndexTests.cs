namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Runs the language rules of <see cref="IContentRouteIndex"/> against <see cref="InMemoryContentRouteIndex"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryLanguageRouteIndexTests : LanguageRouteIndexContractTests
{
    /// <inheritdoc/>
    protected override ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        IReadOnlyList<SiteLanguage> languages,
        CancellationToken ct
    ) =>
        ValueTask.FromResult<IContentRouteIndex>(
            new InMemoryContentRouteIndex(collections, files, null, languages[0].Tag, languages)
        );

    /// <inheritdoc/>
    protected override IReadOnlyList<(string Code, string File)>? WarningsOf(IContentRouteIndex index) =>
        ((InMemoryContentRouteIndex)index).Warnings;
}
