namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Giscus;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class GiscusSettingsTests
{
    private static ServiceProvider Provider()
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FixedSite());
        _ = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddGiscus(o =>
            {
                o.Repo = "example-org/example-repo";
                o.RepoId = "R_example";
                o.Category = "Announcements";
                o.CategoryId = "DIC_example";
            });
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task AddGiscus_RegistersTheGiscusSection_WithFlatFieldsOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider();

        var fields = await provider.GetRequiredService<ISiteSettings>().GetFieldsAsync("giscus", ct);

        _ = await Assert.That(fields).IsNotNull();
        _ = await Assert
            .That(fields!.Select(f => f.Name))
            .IsEquivalentTo([
                "Repo",
                "RepoId",
                "Category",
                "CategoryId",
                "Mapping",
                "ReactionsEnabled",
                "InputPosition",
                "Theme",
            ]);
    }

    [Test]
    [Arguments("Repo", "no-slash")]
    [Arguments("Mapping", "number")]
    [Arguments("InputPosition", "left")]
    [Arguments("Theme", "https://example.test/x.css")]
    public async Task Save_InvalidValue_IsRejectedWithFieldMessage(string name, string value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider();

        var result = await provider
            .GetRequiredService<ISiteSettings>()
            .SaveAsync("giscus", new Dictionary<string, string?> { [name] = value }, ct);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Errors.ContainsKey(name)).IsTrue();
    }

    [Test]
    public async Task Save_ValidValues_AreReadBackTyped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider();
        var settings = provider.GetRequiredService<ISiteSettings>();

        var result = await settings.SaveAsync(
            "giscus",
            new Dictionary<string, string?>
            {
                ["Repo"] = "example-org/other-repo",
                ["Mapping"] = "url",
                ["ReactionsEnabled"] = "false",
            },
            ct
        );
        var options = await settings.GetAsync<GiscusOptions>(ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        _ = await Assert.That(options.Repo).IsEqualTo("example-org/other-repo");
        _ = await Assert.That(options.Mapping).IsEqualTo("url");
        _ = await Assert.That(options.ReactionsEnabled).IsFalse();
        _ = await Assert.That(options.Theme).IsEqualTo("preferred_color_scheme");
    }

    private sealed class FixedSite : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = new("Example Site", new Uri("https://example.test/"), []);
    }
}
