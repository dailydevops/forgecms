namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Seo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Settings;

public class SeoSettingsTests
{
    [Test]
    public async Task AddSeo_OffersNoSettingsSection_BecauseSavedValuesWouldHaveNoEffect(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = SeoTestHost.Provider();

        var settings = provider.GetRequiredService<ISiteSettings>();

        _ = await Assert.That(settings.Sections.Select(r => r.Section)).DoesNotContain("seo");
    }
}
