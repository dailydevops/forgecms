namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Routing;

public class AbsoluteUrlsTests
{
    private static SiteConfiguration Site(string siteBase) => new("T", new Uri(siteBase), []);

    [Test]
    [Arguments("https://example.org", "/neu/", "https://example.org/neu/")]
    [Arguments("https://example.org/", "/neu/", "https://example.org/neu/")]
    [Arguments("https://example.org/base", "/neu/", "https://example.org/base/neu/")]
    [Arguments("https://example.org/base/", "/neu/", "https://example.org/base/neu/")]
    [Arguments("https://example.org/a/b/", "/x", "https://example.org/a/b/x")]
    [Arguments("https://example.org", "/", "https://example.org/")]
    [Arguments("https://example.org/base", "/", "https://example.org/base/")]
    [Arguments("http://example.org:8080/base/", "/p", "http://example.org:8080/base/p")]
    [Arguments("https://example.org/", "/a b/\u00fc&<>'\"?#", "https://example.org/a%20b/%C3%BC%26%3C%3E%27%22%3F%23")]
    public async Task Resolve_JoinsBaseAndAddress(
        string siteBase,
        string address,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        var result = AbsoluteUrls.Resolve(Site(siteBase), address);

        _ = await Assert.That(result).IsEqualTo(expected);
        _ = await Assert.That(result.IndexOf("//", "https://".Length, StringComparison.Ordinal)).IsEqualTo(-1);
    }

    [Test]
    public async Task Resolve_WithAndWithoutTrailingSlashOfTheBase_AreIdentical(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert
            .That(AbsoluteUrls.Resolve(Site("https://example.org/base"), "/x/"))
            .IsEqualTo(AbsoluteUrls.Resolve(Site("https://example.org/base/"), "/x/"));
    }

    [Test]
    [Arguments("")]
    [Arguments("x")]
    [Arguments("//evil.example/x")]
    [Arguments("https://evil.example/x")]
    [Arguments("/a\\b")]
    [Arguments("/a\nb")]
    public async Task Resolve_UnacceptableAddress_Throws(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert
            .That(() => AbsoluteUrls.Resolve(Site("https://example.org/"), address))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Resolve_NullArguments_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(() => AbsoluteUrls.Resolve(null!, "/x")).Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => AbsoluteUrls.Resolve(Site("https://example.org/"), null!))
            .Throws<ArgumentException>();
    }
}
