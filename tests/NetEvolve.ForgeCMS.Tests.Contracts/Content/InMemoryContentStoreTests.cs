namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Runs the <see cref="IContentStore"/> contract against <see cref="InMemoryContentStore"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryContentStoreTests : ContentStoreContractTests
{
    /// <inheritdoc/>
    protected override IContentStore CreateStore() => new InMemoryContentStore(["blog"]);
}
