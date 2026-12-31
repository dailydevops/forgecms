namespace NetEvolve.ForgeCMS.Tests.Integration.Forms;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>Follow-ups of the contact forms (#522): page views, a directive in a listing intro, a failing handler.</summary>
public class FormFollowUpTests
{
    private static async Task<long> ViewsAsync(FormHost host, string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await host.Host.Services.GetRequiredService<PageViewRecorder>().FlushAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var report = await host
            .Host.Services.GetRequiredService<IMetricsStore>()
            .ReadAsync(new MetricsQuery(today.AddDays(-1), today.AddDays(1)), ct);
        return report.Days.Sum(d => d.PageViews.GetValueOrDefault(address));
    }

    [Test]
    public async Task Submit_WithInvalidInput_IsNoPageView(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(
            FormHost.WithHidden(page.Body, ("Name", "A"), ("Email", "x"), ("Message", "y")),
            ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(422);
        _ = await Assert.That(await ViewsAsync(host, "/contact", ct)).IsEqualTo(1L);
    }

    [Test]
    public async Task Listing_WithTheDirectiveInItsIntro_RendersTheFormAndLeavesNoPlaceholder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            extraPages: [new SeedPage("posts/_index.md", "All posts", "Intro\n\n:::form{name=\"contact\"}\n:::")],
            cancellationToken: ct
        );

        var response = await host.GetAsync("/posts/", ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<form id=\"form-contact\"").And.DoesNotContain("forge:dynamic");
    }

    [Test]
    public async Task Page_WithThePlaceholderOfAnUnknownForm_RendersNothingAndLogsAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            extraPages:
            [
                new SeedPage("pages/stray.md", "Stray", "Before\n\n<!--forge:dynamic:form:missing-->\n\nAfter"),
            ],
            cancellationToken: ct
        );

        var response = await host.GetAsync("/stray", ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("After").And.DoesNotContain("forge:dynamic");
        _ = await Assert
            .That(
                host.Host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("'missing'", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task Submit_WhenAHandlerFails_ShowsAFailure_LogsAnError_AndNoSuccess(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            services: s => s.AddSingleton<IEventHandler<FormSubmitted>>(new ThrowingHandler()),
            cancellationToken: ct
        );
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Body).Contains("could not be sent").And.DoesNotContain("class=\"sent\"");
        _ = await Assert.That(response.Body).Contains("value=\"ada@example.test\"");
        _ = await Assert.That(host.Host.Parts.Logs.Entries.Any(e => e.Level == LogLevel.Error)).IsTrue();
        _ = await Assert.That(await ViewsAsync(host, "/contact", ct)).IsEqualTo(1L);
    }

    [Test]
    public async Task Submit_WhenOneOfTwoHandlersFails_ShowsAFailure_AndTheOtherHandlerStillRuns(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            services: s => s.AddSingleton<IEventHandler<FormSubmitted>>(new ThrowingHandler()),
            cancellationToken: ct
        );
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Submit_WhenHandlersSucceed_StillRedirects(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(303);
    }

    private sealed class ThrowingHandler : IEventHandler<FormSubmitted>
    {
        public Task HandleAsync(FormSubmitted message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The mail server is down.");
    }
}
