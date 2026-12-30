namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using static ReadingAidsHost;

/// <summary>
/// The related posts and the cards of a page come from the collection snapshot: the number of full item reads does not
/// grow with the number of posts that share a tag.
/// </summary>
public class ReadingAidsReadCountTests
{
    private static SeedPage[] Shared(int count) =>
        [
            .. Enumerable
                .Range(1, count)
                .Select(n =>
                    Post($"p{n:00}", $"Post {n:00}", n, "Text.", ("tags", L("common")), ("summary", $"Summary {n:00}"))
                ),
        ];

    [Test]
    public async Task RelatedPosts_ReadNoFullItemPerCandidate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Shared(30), ct: ct);
        _ = await host.GetAsync("/posts/p01", cancellationToken: ct);
        var before = host.Parts.CountingStore.Gets;

        var response = await host.GetAsync("/posts/p02", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(host.Sink().Post("Post 02").Aids.RelatedPosts!.Posts.Count).IsEqualTo(3);
        // The post itself; nothing per candidate or per card.
        _ = await Assert.That(host.Parts.CountingStore.Gets - before).IsLessThanOrEqualTo(1);
    }

    [Test]
    public async Task ListPage_ReadsNoFullItemPerCard(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Shared(30), ct: ct);
        _ = await host.GetAsync("/posts/p01", cancellationToken: ct);
        var before = host.Parts.CountingStore.Gets;

        var response = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Summary 30");
        _ = await Assert.That(host.Parts.CountingStore.Gets - before).IsEqualTo(0);
    }

    [Test]
    public async Task TermPage_ReadsNoFullItemPerCard(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Shared(30), ct: ct);
        _ = await host.GetAsync("/posts/p01", cancellationToken: ct);
        var before = host.Parts.CountingStore.Gets;

        var response = await host.GetAsync("/tags/common/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(host.Parts.CountingStore.Gets - before).IsEqualTo(0);
    }
}
