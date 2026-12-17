namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Runs the <see cref="IContentRouteIndex"/> contract against <see cref="InMemoryContentRouteIndex"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryContentRouteIndexTests : RouteIndexContractTests
{
    /// <inheritdoc/>
    protected override ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        ReservedPrefixSet reserved,
        CancellationToken ct
    ) => ValueTask.FromResult<IContentRouteIndex>(new InMemoryContentRouteIndex(collections, files, reserved));
}
