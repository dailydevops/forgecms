namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Configuration;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Configuration;

public class SiteConfigurationLoaderBaseUrlTests
{
    private static SiteConfigurationLoader Loader(string baseUrlYaml)
    {
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        File.WriteAllText(Path.Combine(dir, "forgecms.yaml"), $"site:\n  title: T\n  baseUrl: {baseUrlYaml}\n");
        return new(dir, NullLogger<SiteConfigurationLoader>.Instance);
    }

    public static IEnumerable<Func<string>> Rejected()
    {
        yield return () => "/x";
        yield return () => "file:///x";
        yield return () => "ftp://example.com";
        yield return () => "'javascript:alert(1)'";
        yield return () => "mailto:a@example.com";
        yield return () => "//example.com";
        yield return () => "http://";
        yield return () => "'C:\\x'";
        yield return () => "'\\\\server\\share'";
        yield return () => "https://user:pw@example.com";
        yield return () => "https://user@example.com";
        yield return () => "https://example.com/?a=b";
        yield return () => "https://example.com/#top";
        yield return () => "\"https://exa\\x01mple.com\"";
        yield return () => "\"https://example.com/\\x07\"";
        yield return () => "\"https://example.com/\\tx\"";
        yield return () => "https://" + new string('a', 70_000) + ".com";
    }

    [Test]
    [MethodDataSource(nameof(Rejected))]
    public async Task Load_BaseUrlNotHttpWithHost_ThrowsConfigurationErrorAtLine3(string yaml)
    {
        var ex = await Assert.That(Loader(yaml).Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsEqualTo(3);
        _ = await Assert.That(ex.Message).Contains("forgecms.yaml(3,");
    }

    public static IEnumerable<Func<string>> Accepted()
    {
        yield return () => "https://example.com";
        yield return () => "http://localhost:5000/base/";
        yield return () => "https://[::1]:5001/";
        yield return () => "https://bücher.example/";
    }

    [Test]
    [MethodDataSource(nameof(Accepted))]
    public async Task Load_ValidBaseUrl_IsAccepted(string yaml)
    {
        var loader = Loader(yaml);
        loader.Load();

        _ = await Assert.That(loader.Current.BaseUrl.Scheme).StartsWith("http");
    }

    [Test]
    [Arguments("file:///x")]
    [Arguments("ftp://example.com")]
    [Arguments("https://user:pw@example.com")]
    [Arguments("https://example.com/?a=b")]
    [Arguments("https://example.com/#top")]
    public async Task Site_InvalidBaseUrl_ThrowsArgumentException(string text) =>
        _ = await Assert.That(() => new SiteConfiguration("T", new Uri(text), [])).Throws<ArgumentException>();

    [Test]
    public async Task Site_RelativeBaseUrl_ThrowsArgumentException() =>
        _ = await Assert
            .That(() => new SiteConfiguration("T", new Uri("/x", UriKind.Relative), []))
            .Throws<ArgumentException>();
}
