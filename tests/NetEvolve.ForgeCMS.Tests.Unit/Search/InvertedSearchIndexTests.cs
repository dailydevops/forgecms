namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Tests.Contracts.Search;

/// <summary>Runs the shared <see cref="ISearchIndex"/> contract against the index of the core.</summary>
[UnitTest]
[InheritsTests]
public sealed class InvertedSearchIndexTests : SearchIndexContractTests
{
    /// <inheritdoc/>
    protected override ISearchIndex Create() => new InvertedSearchIndex();
}
