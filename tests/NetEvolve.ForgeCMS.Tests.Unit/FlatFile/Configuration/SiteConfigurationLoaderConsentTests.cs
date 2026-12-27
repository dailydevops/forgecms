namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Configuration;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.FlatFile.Configuration;

/// <summary>The <c>consent:</c> section of <c>forgecms.yaml</c>.</summary>
public class SiteConfigurationLoaderConsentTests
{
    // "consent:" starts on line 4.
    private const string Site = "site:\n  title: T\n  baseUrl: https://example.org\n";
    private const string Full =
        "consent:\n  title: Privacy\n  text: We ask first.\n  acceptLabel: Accept\n  declineLabel: Decline\n  settingsLabel: Privacy settings\n";

    private static SiteConfigurationLoader Loader(string yaml)
    {
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        File.WriteAllText(Path.Combine(dir, "forgecms.yaml"), yaml);
        return new(dir, NullLogger<SiteConfigurationLoader>.Instance);
    }

    [Test]
    public async Task Load_NoSection_IsOff()
    {
        var loader = Loader(Site);
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner).IsNull();
    }

    [Test]
    public async Task Load_ValidSection_IsReadWithDefaults()
    {
        var loader = Loader(Site + Full);
        loader.Load();

        var banner = loader.Current.ConsentBanner!;
        _ = await Assert.That(banner.Title).IsEqualTo("Privacy");
        _ = await Assert.That(banner.Text).IsEqualTo("We ask first.");
        _ = await Assert.That(banner.AcceptLabel).IsEqualTo("Accept");
        _ = await Assert.That(banner.DeclineLabel).IsEqualTo("Decline");
        _ = await Assert.That(banner.SettingsLabel).IsEqualTo("Privacy settings");
        _ = await Assert.That(banner.TextVersion).IsEqualTo("1");
        _ = await Assert.That(banner.ValidityMonths).IsEqualTo(6);
        _ = await Assert.That(loader.Current.Sections.ContainsKey("consent")).IsFalse();
    }

    [Test]
    public async Task Load_VersionAndMonths_AreRead()
    {
        var loader = Loader(Site + Full + "  version: v2\n  months: 12\n");
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner!.TextVersion).IsEqualTo("v2");
        _ = await Assert.That(loader.Current.ConsentBanner!.ValidityMonths).IsEqualTo(12);
    }

    [Test]
    [Arguments("title")]
    [Arguments("text")]
    [Arguments("acceptLabel")]
    [Arguments("declineLabel")]
    [Arguments("settingsLabel")]
    public async Task Load_MissingText_FailsTheStartWithFileAndLine(string key)
    {
        var lines = Full.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(l => !l.StartsWith($"  {key}:", StringComparison.Ordinal));
        var ex = await Assert
            .That(Loader(Site + string.Join('\n', lines) + "\n").Load)
            .Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.FilePath).EndsWith("forgecms.yaml");
        _ = await Assert.That(ex.Line).IsEqualTo(5);
        _ = await Assert.That(ex.Message).Contains($"'{key}'");
    }

    [Test]
    [Arguments("  months: 0\n")]
    [Arguments("  months: 13\n")]
    [Arguments("  months: -1\n")]
    [Arguments("  months: 99999999999\n")]
    [Arguments("  months: six\n")]
    [Arguments("  months: 6.5\n")]
    [Arguments("  months: \"6\"\n")]
    [Arguments("  months: [6]\n")]
    [Arguments("  months:\n")]
    [Arguments("  version: \"\"\n")]
    [Arguments("  version: [1]\n")]
    [Arguments("  title: [a]\n")]
    [Arguments("  other: x\n")]
    public async Task Load_InvalidKey_FailsTheStartAtTheLine(string extra)
    {
        ArgumentNullException.ThrowIfNull(extra);
        var isTitle = extra.StartsWith("  title:", StringComparison.Ordinal);
        var replaced = isTitle ? Full.Replace("  title: Privacy\n", extra, StringComparison.Ordinal) : Full + extra;
        var ex = await Assert.That(Loader(Site + replaced).Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.FilePath).EndsWith("forgecms.yaml");
        _ = await Assert.That(ex.Line).IsEqualTo(isTitle ? 5 : 10);
    }

    [Test]
    [Arguments("consent: true\n")]
    [Arguments("consent:\n")]
    [Arguments("consent: [a]\n")]
    public async Task Load_SectionNotAMapping_Fails(string section)
    {
        var ex = await Assert.That(Loader(Site + section).Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsEqualTo(4);
        _ = await Assert.That(ex.Message).Contains("'consent' must be a mapping");
    }

    private static string WithLine(string key, string value) =>
        Site
        + string.Join(
            '\n',
            Full.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.StartsWith($"  {key}:", StringComparison.Ordinal) ? $"  {key}: {value}" : l)
        )
        + "\n";

    [Test]
    [Arguments("title", 101)]
    [Arguments("text", 1001)]
    [Arguments("acceptLabel", 51)]
    [Arguments("declineLabel", 51)]
    [Arguments("settingsLabel", 51)]
    public async Task Load_TooLong_Fails(string key, int length)
    {
        var ex = await Assert
            .That(Loader(WithLine(key, new string('x', length))).Load)
            .Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsGreaterThan(4);
        _ = await Assert.That(ex.Message).Contains($"'consent.{key}'");
    }

    [Test]
    public async Task Load_VersionTooLong_Fails()
    {
        var ex = await Assert
            .That(Loader(Site + Full + $"  version: {new string('x', 33)}\n").Load)
            .Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsEqualTo(10);
    }

    [Test]
    public async Task Load_MaximumLengths_AreAccepted()
    {
        var loader = Loader(WithLine("text", new string('x', 1000)));
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner!.Text.Length).IsEqualTo(1000);
    }

    [Test]
    public async Task Load_ControlCharacter_Fails()
    {
        var ex = await Assert
            .That(Loader(WithLine("acceptLabel", "\"Acc\\u0007ept\"")).Load)
            .Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsEqualTo(7);
    }

    [Test]
    public async Task Reload_InvalidSection_KeepsTheLastValidValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        var file = Path.Combine(dir, "forgecms.yaml");
        await File.WriteAllTextAsync(file, Site + Full, cancellationToken);
        var loader = new SiteConfigurationLoader(dir, NullLogger<SiteConfigurationLoader>.Instance);
        loader.Load();

        await File.WriteAllTextAsync(file, Site + Full + "  months: 13\n", cancellationToken);

        _ = await Assert.That(loader.Reload()).IsFalse();
        _ = await Assert.That(loader.Current.ConsentBanner!.ValidityMonths).IsEqualTo(6);
    }
}
