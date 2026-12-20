namespace NetEvolve.ForgeCMS.Tests.Integration.Telemetry;

using System.Diagnostics;
using Markdig;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Telemetry;
using NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;
using NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

/// <summary>
/// The optional activity source: every traced layer works the same without it, and a failure ends the spans of the
/// layers it passes through as errors.
/// </summary>
public class CoreWithoutActivitiesTests
{
    private sealed class FailingConfigurator : IMarkdownPipelineConfigurator
    {
        public void Configure(MarkdownPipelineBuilder builder) =>
            builder.DocumentProcessed += _ => throw new InvalidOperationException("synthetic parse failure");
    }

    private sealed class CancellingConfigurator : IMarkdownPipelineConfigurator
    {
        public void Configure(MarkdownPipelineBuilder builder) =>
            builder.DocumentProcessed += _ => throw new OperationCanceledException();
    }

    private static void WithoutActivities(IServiceCollection services)
    {
        _ = services.RemoveAll<ForgeCmsActivities>();
        _ = services.RemoveAll<ISearchIndexObserver>();
    }

    private static void WithoutActivities(IServiceCollection services, IMarkdownPipelineConfigurator configurator)
    {
        WithoutActivities(services);
        _ = services.AddSingleton(configurator);
    }

    [Test]
    public async Task EveryLayer_ServesTheSamePages_WithoutTheActivitySource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(services: WithoutActivities, cancellationToken: ct);
        _ = await Assert.That(host.Services.GetService<ForgeCmsActivities>()).IsNull();

        var miss = await host.GetAsync("/about", cancellationToken: ct);
        var memory = await host.GetAsync("/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var stored = await host.GetAsync("/about", cancellationToken: ct);
        var cookie = await host.GetAsync("/about", h => h["X-Test-Cookie"] = "1", ct);
        var user = await host.GetAsync("/about", h => h["X-Test-User"] = "1", ct);
        var missing = await host.GetAsync("/does-not-exist", cancellationToken: ct);

        _ = await Assert.That(miss.Status).IsEqualTo(200);
        _ = await Assert.That(memory.Body).IsEqualTo(miss.Body);
        _ = await Assert.That(stored.Body).IsEqualTo(miss.Body);
        _ = await Assert.That(cookie.Status).IsEqualTo(200);
        _ = await Assert.That(user.Status).IsEqualTo(200);
        _ = await Assert.That(missing.Status).IsEqualTo(404);
    }

    [Test]
    public async Task AFailingRender_WithoutTheActivitySource_ThrowsTheOriginalException(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            services: s => WithoutActivities(s, new FailingConfigurator()),
            cancellationToken: ct
        );

        var response = await Try(host, ct);

        _ = await Assert.That(response).IsEqualTo(500);
    }

    [Test]
    public async Task ACancelledRender_WithoutTheActivitySource_DoesNotBecomeAFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            services: s => WithoutActivities(s, new CancellingConfigurator()),
            cancellationToken: ct
        );

        var response = await Try(host, ct);

        _ = await Assert.That(response).IsNotEqualTo(200);
    }

    private static async Task<int> Try(StaticHost host, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return (await host.GetAsync("/about", cancellationToken: ct)).Status;
        }
        catch (OperationCanceledException)
        {
            return -1;
        }
    }

    [Test]
    public async Task AFailingRequest_IsAnErrorSpanInEveryLayer_WithoutText(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            services: s => s.AddSingleton<IMarkdownPipelineConfigurator>(new FailingConfigurator()),
            cancellationToken: ct
        );
        using var collector = new ActivityCollector(host.Services.GetRequiredService<ActivitySourceFactory>());

        try
        {
            _ = await host.GetAsync("/about", cancellationToken: ct);
        }
        catch (InvalidOperationException)
        {
            // The failure reaches the caller; what matters is how the spans ended.
        }

        foreach (
            var name in new[]
            {
                "forgecms.static.request",
                "forgecms.page.cache",
                "forgecms.page.render",
                "forgecms.markdown.parse",
            }
        )
        {
            var span = collector.Of(name).Single();
            _ = await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
            _ = await Assert.That(span.StatusDescription).IsNull();
        }
    }
}
