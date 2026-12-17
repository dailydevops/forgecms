namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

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
}
