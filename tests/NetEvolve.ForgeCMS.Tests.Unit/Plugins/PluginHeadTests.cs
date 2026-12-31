namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class PluginHeadTests
{
    private static (ServiceProvider Provider, ListLoggerProvider Logs) Provider(Action<IForgeCmsBuilder> configure)
    {
        var logs = new ListLoggerProvider();
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
        configure(services.AddForgeCms().UseTempAuditDirectory());
        return (services.BuildServiceProvider(), logs);
    }

    private static async Task<string> RenderAsync(
        IServiceProvider provider,
        string? description = null,
        CancellationToken cancellationToken = default
    ) =>
        await provider
            .GetRequiredService<IHeadContributionRenderer>()
            .RenderAsync(new HeadModel { Description = description }, cancellationToken);

    [Test]
    public async Task Render_NoPlugin_IsEmpty(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (provider, _) = Provider(_ => { });
        await using var _1 = provider;

        _ = await Assert.That(await RenderAsync(provider, null, ct)).IsEmpty();
    }

    [Test]
    public async Task Render_IsOrderedByPluginName_NotByRegistrationOrder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (provider, _) = Provider(b => b.AddForgeCmsPlugin<BetaPlugin>().AddForgeCmsPlugin<AlphaPlugin>());
        await using var _1 = provider;

        var html = await RenderAsync(provider, null, ct);

        _ = await Assert
            .That(html)
            .IsEqualTo("<meta name=\"order\" content=\"alpha\"><meta name=\"order\" content=\"beta\">");
    }

    [Test]
    public async Task Render_Values_AreEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (provider, _) = Provider(b => b.AddForgeCmsPlugin<SamplePlugin>());
        await using var _1 = provider;

        var html = await RenderAsync(provider, "\"><script>alert(1)</script>", ct);

        _ = await Assert.That(html).DoesNotContain("<script>").And.DoesNotContain("\"><");
        _ = await Assert.That(html).Contains("&lt;script&gt;alert(1)&lt;/script&gt;");
        _ = await Assert.That(html).Contains("&quot;&gt;");
    }

    [Test]
    public async Task Render_WithScopeValidation_RendersFromAScope(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // A host in Development validates scopes by default.
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = Environments.Development }
        );
        // The graph of a minimal host is incomplete; only scope validation matters here.
        _ = builder.Host.UseDefaultServiceProvider(o =>
        {
            o.ValidateScopes = true;
            o.ValidateOnBuild = false;
        });
        _ = builder.Services.AddRazorComponents();
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddForgeCmsPlugin<BetaPlugin>()
            .AddForgeCmsPlugin<AlphaPlugin>();
        await using var provider = builder.Build();

        var html = await RenderAsync(provider.Services, null, ct);

        _ = await Assert
            .That(html)
            .IsEqualTo("<meta name=\"order\" content=\"alpha\"><meta name=\"order\" content=\"beta\">");
    }

    [Test]
    public async Task Render_FailingContribution_IsLeftOutWithWarning_OthersStay(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (provider, logs) = Provider(b =>
            b.AddForgeCmsPlugin<BetaPlugin>().AddForgeCmsPlugin<FailingHeadPlugin>().AddForgeCmsPlugin<AlphaPlugin>()
        );
        await using var _1 = provider;

        var html = await RenderAsync(provider, null, ct);

        _ = await Assert
            .That(html)
            .IsEqualTo("<meta name=\"order\" content=\"alpha\"><meta name=\"order\" content=\"beta\">");
        var (_, _, message) = logs.Entries.Single(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("failed", StringComparison.Ordinal)
        );
        _ = await Assert.That(message).Contains(nameof(FailingHead)).And.Contains("failing");
    }

    [Test]
    public async Task Render_Cancelled_Throws()
    {
        var (provider, _) = Provider(b => b.AddForgeCmsPlugin<AlphaPlugin>());
        await using var _1 = provider;
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () =>
                await provider.GetRequiredService<IHeadContributionRenderer>().RenderAsync(new HeadModel(), cts.Token)
            )
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Component_RendersTheContributionsInsideAPage()
    {
        var (provider, _) = Provider(b => b.AddForgeCmsPlugin<BetaPlugin>().AddForgeCmsPlugin<AlphaPlugin>());
        await using var _1 = provider;
        await using var renderer = new Microsoft.AspNetCore.Components.Web.HtmlRenderer(
            provider,
            provider.GetRequiredService<ILoggerFactory>()
        );

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<HeadContributions>(
                    Microsoft.AspNetCore.Components.ParameterView.FromDictionary(
                        new Dictionary<string, object?> { [nameof(HeadContributions.Model)] = new HeadModel() }
                    )
                )
            ).ToHtmlString()
        );

        _ = await Assert
            .That(html)
            .IsEqualTo("<meta name=\"order\" content=\"alpha\"><meta name=\"order\" content=\"beta\">");
    }
}
