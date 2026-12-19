namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Routing;

public abstract partial class RouteIndexContractTests
{
    [Test]
    public async Task Refresh_KeepsWhatTheIndexServes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var index = await Make([Pages], [F("pages/about.md", ("title", "About"))]);

        await index.RefreshAsync(CancellationToken.None);

        var page = await Expect<PageRoute>(index, "/about");
        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/about.md");
        _ = await Assert
            .That((await index.GetAddressAsync(page.Path, CancellationToken.None))!.Address)
            .IsEqualTo("/about");
    }

    [Test]
    public async Task Refresh_HonorsACanceledToken(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var index = await Make([Pages], [F("pages/about.md", ("title", "About"))]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.That(async () => await index.RefreshAsync(cts.Token)).Throws<OperationCanceledException>();
    }
}
