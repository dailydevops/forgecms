namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Configuration;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.FlatFile.Configuration;

/// <summary>The <c>publishing: review:</c> switch of <c>forgecms.yaml</c>.</summary>
public class SiteConfigurationLoaderReviewTests
{
    private const string Site = "site:\n  title: T\n  baseUrl: https://example.org\n";

    private static string Root(string yaml)
    {
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        File.WriteAllText(Path.Combine(dir, "forgecms.yaml"), yaml);
        return dir;
    }

    private static SiteConfigurationLoader Loader(string yaml) =>
        new(Root(yaml), NullLogger<SiteConfigurationLoader>.Instance);

    [Test]
    [Arguments("", false)]
    [Arguments("publishing:\n  review: true\n", true)]
    [Arguments("publishing:\n  review: false\n", false)]
    [Arguments("publishing: {}\n", false)]
    public async Task Load_Review_IsRead(string section, bool expected)
    {
        var loader = Loader(Site + section);
        loader.Load();

        _ = await Assert.That(loader.Current.ReviewRequired).IsEqualTo(expected);
        _ = await Assert.That(loader.Current.Sections.ContainsKey("publishing")).IsFalse();
    }

    [Test]
    [Arguments("publishing:\n  review: yes\n", 5)]
    [Arguments("publishing:\n  review: \"true\"\n", 5)]
    [Arguments("publishing:\n  review: 1\n", 5)]
    [Arguments("publishing:\n  review:\n", 5)]
    [Arguments("publishing:\n  review: [true]\n", 5)]
    [Arguments("publishing:\n  other: true\n", 5)]
    [Arguments("publishing: true\n", 4)]
    [Arguments("publishing:\n  review: true\n  review: false\n", 6)]
    public async Task Load_InvalidPublishing_FailsTheStartWithFileAndLine(string section, int line)
    {
        var ex = await Assert.That(Loader(Site + section).Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.FilePath).EndsWith("forgecms.yaml");
        _ = await Assert.That(ex.Line).IsEqualTo(line);
    }

    [Test]
    public async Task Reload_Invalid_KeepsTheLastValidValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = Root(Site + "publishing:\n  review: true\n");
        var loader = new SiteConfigurationLoader(root, NullLogger<SiteConfigurationLoader>.Instance);
        loader.Load();

        await File.WriteAllTextAsync(
            Path.Combine(root, "forgecms.yaml"),
            Site + "publishing:\n  review: maybe\n",
            cancellationToken
        );
        var applied = loader.Reload();

        _ = await Assert.That(applied).IsFalse();
        _ = await Assert.That(loader.Current.ReviewRequired).IsTrue();

        await File.WriteAllTextAsync(Path.Combine(root, "forgecms.yaml"), Site, cancellationToken);
        _ = await Assert.That(loader.Reload()).IsTrue();
        _ = await Assert.That(loader.Current.ReviewRequired).IsFalse();
    }
}
