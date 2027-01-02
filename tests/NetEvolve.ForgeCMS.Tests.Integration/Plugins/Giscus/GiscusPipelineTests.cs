namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins.Giscus;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Theme.Standard;

/// <summary>The giscus plugin through the real pipeline: core comments model, default theme post layout and the plugin components.</summary>
public class GiscusPipelineTests
{
    private static Task<Routing.RoutingHost> StartAsync(CancellationToken ct) =>
        LocalizedSite.StartAsync(ct, services: s =>
        {
            _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure));
            _ = new ForgeCmsBuilder(s).AddGiscus(o =>
            {
                o.Repo = "example-org/example-repo";
                o.RepoId = "R_example";
                o.Category = "Announcements";
                o.CategoryId = "DIC_example";
            });
        });

    [Test]
    public async Task Post_HasThePlaceholder_WithThePageLanguage_AndNoGiscusRequestBeforeTheClick(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/posts/post-1", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("data-provider=\"giscus\"").And.Contains("data-lang=\"en\"");
        _ = await Assert.That(response.Body).Contains("data-repo=\"example-org/example-repo\"");
        _ = await Assert.That(response.Body).DoesNotContain("giscus.app");
        _ = await Assert
            .That(response.Body.IndexOf("data-provider=\"giscus\"", StringComparison.Ordinal))
            .IsLessThan(response.Body.IndexOf("</article>", StringComparison.Ordinal));
    }

    [Test]
    public async Task Post_AlreadyCached_ShowsEverySavedValue(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);
        var settings = host.Services.GetRequiredService<ISiteSettings>();
        _ = await host.GetAsync("/posts/post-1", cancellationToken: ct);

        // Twice: a second save right after the first one must not be held back.
        foreach (var repo in new[] { "example-org/second-repo", "example-org/third-repo" })
        {
            var saved = await settings.SaveAsync("giscus", new Dictionary<string, string?> { ["Repo"] = repo }, ct);
            var response = await host.GetAsync("/posts/post-1", cancellationToken: ct);

            _ = await Assert.That(saved.IsValid).IsTrue();
            _ = await Assert.That(response.Body).Contains($"data-repo=\"{repo}\"");
        }
    }

    [Test]
    public async Task Page_HasNoPlaceholder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("data-provider=\"giscus\"");
    }
}
