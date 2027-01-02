namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Runs the <see cref="IContentStore"/> contract against <see cref="InMemoryContentStore"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryContentStoreTests : ContentStoreContractTests
{
    /// <inheritdoc/>
    protected override IContentStore CreateStore() =>
        new InMemoryContentStore(["blog"], collectionFolders: new() { ["manual"] = ManualFolder });

    /// <summary>The in-memory store is as strict as the contract allows: query results carry no body.</summary>
    [Test]
    public async Task Query_ReturnsItemsWithoutBody()
    {
        var store = CreateStore();
        var path = new ContentPath("docs/a.md");
        _ = await store.SaveAsync(
            new()
            {
                Id = ContentId.New(),
                Collection = "docs",
                Path = path,
                Title = "A",
                Body = "text",
            },
            null,
            default
        );

        var listed = (await store.QueryAsync(new ContentQuery("docs", 10), default)).Items.Single();

        _ = await Assert.That(listed.Body).IsEmpty();
        _ = await Assert.That((await store.GetAsync(path, default))!.Body).IsEqualTo("text");
    }
}
