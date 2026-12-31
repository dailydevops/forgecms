namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class SiteConfigurationRulesTests
{
    [Test]
    public async Task ReservedLanguagePrefix_WithAReservedNonDefaultPrefix_ReportsItsIndex()
    {
        var reserved = new ReservedPrefixSet(["/fr"]);

        var clash = SiteConfigurationRules.ReservedLanguagePrefix(
            [new SiteLanguage("de"), new SiteLanguage("fr")],
            "de",
            reserved
        );

        _ = await Assert.That(clash!.Value.Index).IsEqualTo(1);
        _ = await Assert.That(clash.Value.Reason).Contains("'/fr'");
    }

    [Test]
    public async Task ReservedLanguagePrefix_ForTheDefaultOrASingleLanguage_IsNull()
    {
        var reserved = new ReservedPrefixSet(["/de"]);

        _ = await Assert
            .That(
                SiteConfigurationRules.ReservedLanguagePrefix(
                    [new SiteLanguage("de"), new SiteLanguage("en")],
                    "de",
                    reserved
                )
            )
            .IsNull();
        _ = await Assert
            .That(SiteConfigurationRules.ReservedLanguagePrefix([new SiteLanguage("de")], "en", reserved))
            .IsNull();
    }

    [Test]
    public async Task DuplicateFolder_NamesTheFolder() =>
        _ = await Assert.That(SiteConfigurationRules.DuplicateFolder("docs")).Contains("'docs'");
}
