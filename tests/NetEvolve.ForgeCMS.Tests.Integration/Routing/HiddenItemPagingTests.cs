namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;

public class HiddenItemPagingTests
{
    private static readonly string[] Folders = ["a", "b"];

    private static SeedPage Visible(int n) =>
        new($"posts/v{n}.md", $"Visible {n}", "x", null, StandardSite.Day.AddDays(n));

    private static IEnumerable<SeedPage> Cascaded(int count) =>
        Enumerable
            .Range(1, count)
            .Select(n => new SeedPage(
                $"posts/wip/h{n}.md",
                $"Hidden {n}",
                "x",
                null,
                StandardSite.Day.AddDays(100 + n)
            ))
            .Append(
                new SeedPage(
                    "posts/wip/_index.md",
                    "WIP",
                    "x",
                    StandardSite.Meta(("cascade", new Dictionary<string, object?> { ["draft"] = true }))
                )
            );

    private static IEnumerable<SeedPage> Duplicates(int count) =>
        Enumerable
            .Range(1, count)
            .SelectMany(n =>
                Folders.Select(f => new SeedPage(
                    $"posts/{f}/d{n}.md",
                    $"Duplicate {n}{f}",
                    "x",
                    null,
                    StandardSite.Day.AddDays(100 + n)
                ))
            );

    private static Task<RoutingHost> StartAsync(IEnumerable<SeedPage> pages, CancellationToken ct) =>
        RoutingHost.StartAsync(StandardSite.Collections(), [.. pages], cancellationToken: ct);

    [Test]
    public async Task HiddenByCascade_FillingTheFirstPages_DoNotCountForPaging(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([Visible(1), Visible(2), Visible(3), .. Cascaded(4)], ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        var third = await host.GetAsync("/posts/page/3", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("Page 1 of 2").And.Contains(">Visible 3</a>");
        _ = await Assert.That(first.Body).Contains(">Visible 2</a>");
        _ = await Assert.That(second.Body).Contains("Page 2 of 2").And.Contains(">Visible 1</a>");
        _ = await Assert.That(third.Status).IsEqualTo(404);
    }

    [Test]
    public async Task HiddenByDuplicateAddress_DoNotCountForPaging(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([Visible(1), Visible(2), Visible(3), .. Duplicates(2)], ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        var third = await host.GetAsync("/posts/page/3", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("Page 1 of 2").And.Contains(">Visible 3</a>");
        _ = await Assert.That(first.Body).Contains(">Visible 2</a>");
        _ = await Assert.That(second.Body).Contains(">Visible 1</a>");
        _ = await Assert.That(third.Status).IsEqualTo(404);
    }

    [Test]
    public async Task HiddenItems_InTheMiddle_LeaveNoShortPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var middle = Cascaded(2).Select(p => p with { Date = p.Date is { } d ? d.AddDays(-97) : null });
        await using var host = await StartAsync([Visible(1), Visible(2), Visible(3), Visible(4), .. middle], ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("Page 1 of 2");
        _ = await Assert.That(first.Body).Contains(">Visible 4</a>").And.Contains(">Visible 3</a>");
        _ = await Assert.That(second.Body).Contains(">Visible 2</a>").And.Contains(">Visible 1</a>");
    }

    [Test]
    public async Task DuplicatePair_InTheMiddle_LeavesNoShortPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pair = Folders.Select(f => new SeedPage(
            $"posts/{f}/m.md",
            $"Middle {f}",
            "x",
            null,
            StandardSite.Day.AddHours(60)
        ));
        await using var host = await StartAsync([Visible(1), Visible(2), Visible(3), Visible(4), .. pair], ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        var third = await host.GetAsync("/posts/page/3", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("Page 1 of 2").And.DoesNotContain("Middle");
        _ = await Assert.That(first.Body).Contains(">Visible 4</a>").And.Contains(">Visible 3</a>");
        _ = await Assert.That(second.Body).Contains(">Visible 2</a>").And.Contains(">Visible 1</a>");
        _ = await Assert.That(second.Body).DoesNotContain("Middle");
        _ = await Assert.That(third.Status).IsEqualTo(404);
    }

    [Test]
    public async Task CascadeDraft_ThatTheItemOverrides_StaysListed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var own = new SeedPage(
            "posts/wip/own.md",
            "Own listed",
            "x",
            StandardSite.Meta(("draft", false)),
            StandardSite.Day.AddDays(200)
        );
        await using var host = await StartAsync([Visible(1), Visible(2), Visible(3), .. Cascaded(3), own], ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("Page 1 of 2").And.Contains(">Own listed</a>");
        _ = await Assert.That(first.Body).Contains(">Visible 3</a>").And.DoesNotContain("Hidden");
        _ = await Assert.That(second.Body).Contains(">Visible 2</a>").And.Contains(">Visible 1</a>");
    }

    [Test]
    public async Task PermittedEditor_SeesTheSameOverviewAsAVisitor(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct, extraPages: [.. Cascaded(4)]);
        await using var scope = host;

        foreach (var path in new[] { "/posts/", "/posts/page/2", "/posts/page/3" })
        {
            var visitor = await host.GetAsync(path, cancellationToken: ct);
            var editor = await host.GetAsync(path, headers: PreviewHost.Editor, cancellationToken: ct);

            _ = await Assert.That(visitor.Status).IsEqualTo(200);
            _ = await Assert
                .That(visitor.Body)
                .Contains("of 3")
                .And.DoesNotContain("Hidden")
                .And.DoesNotContain("Draft post");
            _ = await Assert
                .That(editor.Body)
                .Contains("of 3")
                .And.DoesNotContain("Hidden")
                .And.DoesNotContain("Draft post");
        }

        _ = await Assert.That((await host.GetAsync("/posts/page/4", cancellationToken: ct)).Status).IsEqualTo(404);
        _ = await Assert
            .That((await host.GetAsync("/posts/page/4", headers: PreviewHost.Editor, cancellationToken: ct)).Status)
            .IsEqualTo(404);
    }

    [Test]
    public async Task LargeCollection_HalfHidden_ReadsAtMostOnePageOfItems(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const int visible = 5000;
        const int pageSize = 100;
        CollectionDefinition[] collections =
        [
            new(
                "posts",
                "posts",
                new UrlPattern("/posts/{slug}"),
                new ContentSort(ContentSortField.Date, SortDirection.Descending),
                "PostLayout",
                ListingPlaces.None,
                pageSize,
                PagingStyle.Path,
                "page"
            ),
        ];
        var pages = Enumerable
            .Range(1, visible)
            .SelectMany(n =>
                new[]
                {
                    new SeedPage($"posts/v{n}.md", $"Visible {n}", "x", null, StandardSite.Day.AddMinutes(2 * n)),
                    new SeedPage(
                        $"posts/wip/h{n}.md",
                        $"Hidden {n}",
                        "x",
                        null,
                        StandardSite.Day.AddMinutes(2 * n + 1)
                    ),
                }
            )
            .Append(
                new SeedPage(
                    "posts/wip/_index.md",
                    "WIP",
                    "x",
                    StandardSite.Meta(("cascade", new Dictionary<string, object?> { ["draft"] = true }))
                )
            )
            .ToList();
        await using var host = await RoutingHost.StartAsync(collections, pages, cancellationToken: ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var firstGets = host.Parts.CountingStore.Gets;
        var last = await host.GetAsync("/posts/page/50", cancellationToken: ct);
        var lastGets = host.Parts.CountingStore.Gets - firstGets;
        var beyond = await host.GetAsync("/posts/page/51", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("Page 1 of 50").And.Contains($">Visible {visible}</a>");
        _ = await Assert.That(first.Body).DoesNotContain("Hidden");
        _ = await Assert.That(last.Body).Contains("Page 50 of 50").And.Contains(">Visible 1</a>");
        _ = await Assert.That(firstGets).IsLessThanOrEqualTo(pageSize);
        _ = await Assert.That(lastGets).IsLessThanOrEqualTo(pageSize);
        _ = await Assert.That(host.Parts.CountingStore.Queries).IsEqualTo(0);
        _ = await Assert.That(beyond.Status).IsEqualTo(404);
    }

    [Test]
    public async Task ItemTheStoreNoLongerHas_IsSkipped_AndTheCountStaysAsTheIndexGaveIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([Visible(1), Visible(2), Visible(3)], ct);
        host.Parts.CountingIndex.ChangeListed = l => new ListedItems(
            [new ContentPath("posts/ghost.md"), .. l.Paths],
            l.TotalCount
        );

        var first = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Body).Contains("Page 1 of 2").And.Contains(">Visible 3</a>");
    }

    [Test]
    public async Task ItemThatTurnedHiddenSinceTheIndexAnswered_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([Visible(1), .. Cascaded(1), .. Duplicates(1)], ct);
        host.Parts.CountingIndex.ChangeListed = l => new ListedItems(
            [new ContentPath("posts/wip/h1.md"), new ContentPath("posts/a/d1.md"), .. l.Paths],
            l.TotalCount
        );

        var first = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert
            .That(first.Body)
            .Contains(">Visible 1</a>")
            .And.DoesNotContain("Hidden")
            .And.DoesNotContain("Duplicate");
    }

    [Test]
    public async Task OverviewWithNoListedItems_RendersAnEmptyFirstPage_AndTheNextPageIsNotFound(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([Visible(1)], ct);
        host.Parts.CountingIndex.ChangeListed = _ => new ListedItems([], 0);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Body).Contains("Page 1 of 1").And.DoesNotContain(">Visible 1</a>");
        _ = await Assert.That(second.Status).IsEqualTo(404);
    }

    [Test]
    public async Task AllItemsHidden_WithASectionFile_IsNotFoundAtTheOverview(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                .. Cascaded(3),
                new SeedPage(
                    "posts/_index.md",
                    "All posts",
                    "x",
                    StandardSite.Meta(("cascade", new Dictionary<string, object?> { ["draft"] = true }))
                ),
            ],
            ct
        );

        var overview = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(overview.Status).IsEqualTo(404);
    }
}
