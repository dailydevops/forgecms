namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The <c>publishAt</c> front matter key (WP-206): scheduled publishing evaluated against an instant the caller names.</summary>
public abstract partial class RouteIndexContractTests
{
    private static readonly DateTimeOffset Due = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, object?> Cascade(params (string Key, object? Value)[] values) =>
        Fm(("cascade", Fm(values)));

    [Test]
    public async Task PublishAt_BeforeTheFirstEvaluation_HidesTheItemLikeADraft()
    {
        var index = await Make([Pages], [F("pages/soon.md", ("publishAt", "2027-03-01T09:00:00Z"))]);

        await ExpectAddress(index, "pages/soon.md", "/soon", true);
        _ = await Assert.That((await Expect<PageRoute>(index, "/soon")).IsDraft).IsTrue();
    }

    [Test]
    public async Task PublishAt_BeforeTheInstant_StaysHidden_AndNamesTheNextDue()
    {
        var index = await Make([Pages], [F("pages/soon.md", ("publishAt", "2027-03-01T09:00:00Z"))]);

        var result = await index.ReEvaluateAsync(Due.AddSeconds(-1), default);

        _ = await Assert.That(result.Changed).IsEmpty();
        _ = await Assert.That(result.NextDue).IsEqualTo(Due);
        await ExpectAddress(index, "pages/soon.md", "/soon", true);
    }

    [Test]
    public async Task PublishAt_AtTheInstant_BecomesVisible_AndIsReportedOnce()
    {
        var index = await Make([Pages], [F("pages/soon.md", ("publishAt", "2027-03-01T09:00:00Z"))]);
        var id = (await Expect<PageRoute>(index, "/soon")).Id;

        var result = await index.ReEvaluateAsync(Due, default);
        var again = await index.ReEvaluateAsync(Due.AddHours(1), default);

        var change = await Assert.That(result.Changed).HasSingleItem();
        _ = await Assert.That(change!.Id).IsEqualTo(id);
        _ = await Assert.That(change.Path.Value).IsEqualTo("pages/soon.md");
        _ = await Assert.That(change.IsPublic).IsTrue();
        _ = await Assert.That(result.NextDue).IsNull();
        _ = await Assert.That(again.Changed).IsEmpty();
        await ExpectAddress(index, "pages/soon.md", "/soon", false);
        _ = await Assert.That((await Expect<PageRoute>(index, "/soon")).IsDraft).IsFalse();
    }

    [Test]
    public async Task PublishAt_WhenTheClockGoesBack_HidesTheItemAgain()
    {
        var index = await Make([Pages], [F("pages/soon.md", ("publishAt", "2027-03-01T09:00:00Z"))]);
        _ = await index.ReEvaluateAsync(Due.AddHours(1), default);

        var back = await index.ReEvaluateAsync(Due.AddHours(-1), default);

        var change = await Assert.That(back.Changed).HasSingleItem();
        _ = await Assert.That(change!.IsPublic).IsFalse();
        _ = await Assert.That(back.NextDue).IsEqualTo(Due);
        await ExpectAddress(index, "pages/soon.md", "/soon", true);
    }

    [Test]
    public async Task PublishAt_NextDue_IsTheEarliestStillFuture()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a.md", ("publishAt", "2027-03-01T09:00:00Z")),
                F("pages/b.md", ("publishAt", "2027-04-01T09:00:00Z")),
                F("pages/c.md", ("publishAt", "2027-02-01T09:00:00Z")),
            ]
        );

        var result = await index.ReEvaluateAsync(new DateTimeOffset(2027, 2, 15, 0, 0, 0, TimeSpan.Zero), default);

        _ = await Assert.That(result.Changed.Select(c => c.Path.Value)).IsEquivalentTo(["pages/c.md"]);
        _ = await Assert.That(result.NextDue).IsEqualTo(Due);
    }

    [Test]
    public async Task PublishAt_NothingScheduled_ReportsNothing()
    {
        var index = await Make([Pages], [F("pages/a.md")]);

        var result = await index.ReEvaluateAsync(Due, default);

        _ = await Assert.That(result.Changed).IsEmpty();
        _ = await Assert.That(result.NextDue).IsNull();
        await ExpectAddress(index, "pages/a.md", "/a", false);
    }

    [Test]
    [Arguments("2027-03-01", 0, 0)]
    [Arguments("2027-03-01T10:00:00+02:00", 8, 0)]
    [Arguments("2027-03-01T08:30", 8, 30)]
    public async Task PublishAt_Formats_AreReadAsUtcUnlessAnOffsetIsGiven(string value, int hour, int minute)
    {
        var index = await Make([Pages], [F("pages/a.md", ("publishAt", value))]);
        var instant = new DateTimeOffset(2027, 3, 1, hour, minute, 0, TimeSpan.Zero);

        var before = await index.ReEvaluateAsync(instant.AddSeconds(-1), default);
        var at = await index.ReEvaluateAsync(instant, default);

        _ = await Assert.That(before.NextDue).IsEqualTo(instant);
        _ = await Assert.That(at.Changed).HasSingleItem();
    }

    [Test]
    [Arguments("tomorrow")]
    [Arguments("2027-13-01")]
    [Arguments("")]
    public async Task PublishAt_InvalidValue_HidesTheItemForever(string value)
    {
        var index = await Make([Pages], [F("pages/a.md", ("publishAt", value))]);

        var result = await index.ReEvaluateAsync(DateTimeOffset.MaxValue, default);

        _ = await Assert.That(result.Changed).IsEmpty();
        _ = await Assert.That(result.NextDue).IsNull();
        await ExpectAddress(index, "pages/a.md", "/a", true);
    }

    [Test]
    public async Task PublishAt_ANumber_IsInvalid()
    {
        var index = await Make([Pages], [F("pages/a.md", ("publishAt", 2027L))]);

        _ = await index.ReEvaluateAsync(DateTimeOffset.MaxValue, default);

        await ExpectAddress(index, "pages/a.md", "/a", true);
    }

    [Test]
    public async Task PublishAt_WithDraftTrue_StaysADraft()
    {
        var index = await Make([Pages], [F("pages/a.md", ("draft", true), ("publishAt", "2020-01-01"))]);

        var result = await index.ReEvaluateAsync(Due, default);

        _ = await Assert.That(result.Changed).IsEmpty();
        _ = await Assert.That(result.NextDue).IsNull();
        await ExpectAddress(index, "pages/a.md", "/a", true);
    }

    [Test]
    public async Task PublishAt_FromACascade_IsNotApplied()
    {
        var index = await Make(
            [Pages],
            [new RouteSeedFile("pages/docs/_index.md", Cascade(("publishAt", "2099-01-01"))), F("pages/docs/a.md")]
        );

        _ = await Assert.That((await index.ReEvaluateAsync(Due, default)).NextDue).IsNull();
        await ExpectAddress(index, "pages/docs/a.md", "/docs/a", false);
    }

    [Test]
    public async Task PublishAt_ACascadedDraftTrue_StillWins()
    {
        var index = await Make(
            [Pages],
            [
                new RouteSeedFile("pages/docs/_index.md", Cascade(("draft", true))),
                F("pages/docs/a.md", ("publishAt", "2020-01-01")),
            ]
        );

        _ = await index.ReEvaluateAsync(Due, default);

        await ExpectAddress(index, "pages/docs/a.md", "/docs/a", true);
    }

    [Test]
    public async Task PublishAt_ListingsAndTerms_FollowTheInstant()
    {
        var index = await Make(
            [Posts],
            [F("posts/a.md", ("publishAt", "2027-03-01T09:00:00Z"), ("tags", "news")), F("posts/b.md")]
        );

        var before = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);
        var termsBefore = await index.GetTermsAsync(TermKind.Tag, default);
        var termRouteBefore = await index.ResolveAsync("/tags/news/", default);
        _ = await index.ReEvaluateAsync(Due, default);
        var after = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);
        var termsAfter = await index.GetTermsAsync(TermKind.Tag, default);
        var listing = await index.GetTermItemsAsync(TermKind.Tag, "news", 1, 10, default);

        _ = await Assert.That(Paths(before)).IsEquivalentTo(["posts/b.md"]);
        _ = await Assert.That(termsBefore).IsEmpty();
        _ = await Assert.That(termRouteBefore).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(Paths(after)).IsEquivalentTo(["posts/a.md", "posts/b.md"]);
        _ = await Assert.That(termsAfter.Select(t => t.Slug)).IsEquivalentTo(["news"]);
        _ = await Assert.That(Paths(listing!.Items)).IsEquivalentTo(["posts/a.md"]);
    }

    [Test]
    public async Task PublishAt_PageLocalFilesAndAliases_FollowThePage()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/guide/index.md", ("publishAt", "2027-03-01T09:00:00Z"), ("aliases", "/old")),
                new RouteSeedFile("pages/guide/pic.png", new Dictionary<string, object?>()),
            ]
        );

        _ = await Assert.That((await Expect<PageAssetRoute>(index, "/guide/pic.png")).IsDraft).IsTrue();
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/old")).IsDraft).IsTrue();

        _ = await index.ReEvaluateAsync(Due, default);

        _ = await Assert.That((await Expect<PageAssetRoute>(index, "/guide/pic.png")).IsDraft).IsFalse();
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/old")).IsDraft).IsFalse();
    }

    [Test]
    public async Task PublishAt_ReEvaluate_HonorsCancellation()
    {
        var index = await Make([Pages], [F("pages/a.md")]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.ReEvaluateAsync(Due, cts.Token))
            .Throws<OperationCanceledException>();
    }
}
