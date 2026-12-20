namespace NetEvolve.ForgeCMS.Tests.Unit.Telemetry;

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Telemetry;
using NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;

public sealed class ActivityCollectorWaitTests
{
    [Test]
    public async Task WaitForAsync_ReturnsAsSoonAsTheSpanArrivesLate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = new ServiceCollection().AddLogging().AddForgeTracing().BuildServiceProvider();
        var activities = provider.GetRequiredService<ForgeCmsActivities>();
        using var collector = new ActivityCollector(provider.GetRequiredService<ActivitySourceFactory>());
        var span = activities.Start("forgecms.page.render");
        _ = Task.Run(
            async () =>
            {
                await Task.Delay(100, CancellationToken.None);
                activities.Stop(span, "content", "success");
            },
            CancellationToken.None
        );

        await collector.WaitForAsync(a => a.Count > 0, "the render span", cancellationToken: ct);

        _ = await Assert.That(collector.Of("forgecms.page.render").Count).IsEqualTo(1);
    }

    [Test]
    public async Task WaitForAsync_OnTimeout_NamesTheMissingSpan(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = new ServiceCollection().AddLogging().AddForgeTracing().BuildServiceProvider();
        using var collector = new ActivityCollector(provider.GetRequiredService<ActivitySourceFactory>());

        var error = await Assert
            .That(async () =>
                await collector.WaitForAsync(
                    a => a.Count > 0,
                    "the synthetic missing span",
                    TimeSpan.FromMilliseconds(50),
                    ct
                )
            )
            .Throws<TimeoutException>();

        _ = await Assert.That(error!.Message).Contains("the synthetic missing span");
    }
}
