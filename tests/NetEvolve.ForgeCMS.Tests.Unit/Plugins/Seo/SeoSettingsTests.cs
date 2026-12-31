namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Seo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Plugins.Seo;

public class SeoSettingsTests
{
    [Test]
    public async Task AddSeo_RegistersTheSeoSection_WithFlatFieldsOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = SeoTestHost.Provider();

        var fields = await provider.GetRequiredService<ISiteSettings>().GetFieldsAsync("seo", ct);

        _ = await Assert.That(fields).IsNotNull();
        _ = await Assert
            .That(fields!.Select(f => f.Name))
            .IsEquivalentTo(["OpenGraph", "JsonLd", "FeedLinks", "Robots", "DefaultImage", "DescriptionMaxLength"]);
    }

    [Test]
    [Arguments("49")]
    [Arguments("301")]
    public async Task Save_DescriptionMaxLengthOutOfRange_IsRejectedWithFieldMessage(string value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = SeoTestHost.Provider();
        var settings = provider.GetRequiredService<ISiteSettings>();

        var result = await settings.SaveAsync(
            "seo",
            new Dictionary<string, string?> { ["DescriptionMaxLength"] = value },
            ct
        );

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Errors.ContainsKey("DescriptionMaxLength")).IsTrue();
    }

    [Test]
    public async Task Save_ValidValues_AreReadBackTyped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = SeoTestHost.Provider();
        var settings = provider.GetRequiredService<ISiteSettings>();

        var result = await settings.SaveAsync(
            "seo",
            new Dictionary<string, string?> { ["DescriptionMaxLength"] = "200", ["OpenGraph"] = "false" },
            ct
        );
        var options = await settings.GetAsync<SeoOptions>(ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        _ = await Assert.That(options.DescriptionMaxLength).IsEqualTo(200);
        _ = await Assert.That(options.OpenGraph).IsFalse();
        _ = await Assert.That(options.JsonLd).IsTrue();
    }
}
