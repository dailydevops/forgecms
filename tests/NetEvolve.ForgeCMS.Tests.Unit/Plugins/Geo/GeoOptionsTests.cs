namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Geo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Plugins.Geo;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class GeoOptionsTests
{
    private static ServiceProvider Provider(Action<GeoOptions>? options = null)
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FixedSite());
        _ = services.AddForgeCms().UseTempAuditDirectory().AddGeo(options);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task AddGeo_OffersNoSettingsSection_BecauseSavedValuesWouldHaveNoEffect(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider();

        var settings = provider.GetRequiredService<ISiteSettings>();

        _ = await Assert.That(settings.Sections.Select(r => r.Section)).DoesNotContain("geo");
    }

    [Test]
    [Arguments(0)]
    [Arguments(1001)]
    public async Task AddGeo_MaxItemsOutOfRange_StopsTheStart(int value) =>
        _ = await Assert.That(() => Provider(o => o.MaxItems = value)).Throws<ArgumentException>();

    [Test]
    public async Task AddGeo_TooManyCrawlers_StopsTheStart() =>
        _ = await Assert
            .That(() =>
                Provider(o =>
                {
                    for (var i = 0; i < GeoOptions.MaxDisallowedCrawlers + 1; i++)
                    {
                        o.DisallowedCrawlers.Add("Bot" + i);
                    }
                })
            )
            .Throws<ArgumentException>();

    private sealed class FixedSite : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = new("Example Site", new Uri("https://example.test/"), []);
    }
}
