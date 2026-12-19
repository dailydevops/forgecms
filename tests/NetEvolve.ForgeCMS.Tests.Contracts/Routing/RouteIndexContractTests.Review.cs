namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>An item in review (<c>draft: true</c> plus <c>status: review</c>) is never public; a contradicting one is.</summary>
public abstract partial class RouteIndexContractTests
{
    [Test]
    public async Task Review_ItemInReview_IsHiddenLikeADraft()
    {
        var index = await Make(
            [Posts],
            [F("posts/a.md", ("draft", true), ("status", "review"), ("tags", "news")), F("posts/b.md")]
        );

        await ExpectAddress(index, "posts/a.md", "/posts/a", true);
        _ = await Assert.That((await Expect<PageRoute>(index, "/posts/a")).IsDraft).IsTrue();
        var listed = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);
        _ = await Assert.That(Paths(listed)).IsEquivalentTo(["posts/b.md"]);
        _ = await Assert.That(await index.GetTermsAsync(TermKind.Tag, default)).IsEmpty();
    }

    [Test]
    public async Task Review_WithDraftFalse_IsPublic()
    {
        var index = await Make([Posts], [F("posts/a.md", ("draft", false), ("status", "review"))]);

        await ExpectAddress(index, "posts/a.md", "/posts/a", false);
        var listed = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);
        _ = await Assert.That(Paths(listed)).IsEquivalentTo(["posts/a.md"]);
    }
}
