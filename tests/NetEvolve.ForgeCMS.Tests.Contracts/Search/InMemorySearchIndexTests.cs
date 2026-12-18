namespace NetEvolve.ForgeCMS.Tests.Contracts.Search;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Runs the <see cref="ISearchIndex"/> contract against <see cref="InMemorySearchIndex"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemorySearchIndexTests : SearchIndexContractTests
{
    /// <inheritdoc/>
    protected override ISearchIndex Create() => new InMemorySearchIndex();
}
