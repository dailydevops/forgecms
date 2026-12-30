namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Runs the <see cref="IContentRevisionStore"/> contract against <see cref="InMemoryContentRevisionStore"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryContentRevisionStoreTests : ContentRevisionStoreContractTests
{
    /// <inheritdoc/>
    protected override (IContentStore Content, IContentRevisionStore Revisions) Create(int maxRevisions)
    {
        var revisions = new InMemoryContentRevisionStore(maxRevisions);
        return (new InMemoryContentStore(["blog"], revisions), revisions);
    }
}
