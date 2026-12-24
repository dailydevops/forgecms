namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using static HeadExpected;

/// <summary>The head model on a site with several languages (WP-130g).</summary>
public class HeadLanguageTests
{
    private const string HomeDe = "Synthetic Site|https://example.test/de/";

    [Test]
    public async Task DefaultLanguagePage_HasCanonicalAlternatesAndSelfAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartLocalizedAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/about", ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Lang")).IsEqualTo("en");
        _ = await Assert.That(HeadSite.Line(head, "Kind")).IsEqualTo("Page");
        _ = await Assert.That(HeadSite.Line(head, "Url")).IsEqualTo($"{Base}/about");
        _ = await Assert.That(HeadSite.Line(head, "Canonical")).IsEqualTo($"{Base}/about");
        _ = await Assert.That(HeadSite.Line(head, "Alternates")).Contains($"de|{Base}/de/about");
        _ = await Assert.That(HeadSite.Line(head, "Crumbs")).IsEqualTo($"{Home};About us|{Base}/about");
        _ = await Assert.That(HeadSite.Line(head, "Feeds")).IsEqualTo(Feeds);
    }

    [Test]
    public async Task TranslatedPage_CarriesItsLanguageAndThePrefixedAddresses(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartLocalizedAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/de/about", ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Title")).IsEqualTo("Über uns");
        _ = await Assert.That(HeadSite.Line(head, "Lang")).IsEqualTo("de");
        _ = await Assert.That(HeadSite.Line(head, "Url")).IsEqualTo($"{Base}/de/about");
        _ = await Assert.That(HeadSite.Line(head, "Canonical")).IsEqualTo($"{Base}/de/about");
        _ = await Assert.That(HeadSite.Line(head, "Crumbs")).IsEqualTo($"{HomeDe};Über uns|{Base}/de/about");
        // The feeds are the site-wide ones, not those of a language.
        _ = await Assert.That(HeadSite.Line(head, "Feeds")).IsEqualTo(Feeds);
    }

    [Test]
    public async Task FallbackPage_IsInTheDefaultLanguage_ButAtThePrefixedAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartLocalizedAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/de/contact", ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Title")).IsEqualTo("Contact");
        _ = await Assert.That(HeadSite.Line(head, "Lang")).IsEqualTo("en");
        _ = await Assert.That(HeadSite.Line(head, "Url")).IsEqualTo($"{Base}/de/contact");
        _ = await Assert.That(HeadSite.Line(head, "Canonical")).IsEqualTo($"{Base}/contact");
        _ = await Assert.That(HeadSite.Line(head, "Crumbs")).IsEqualTo($"{HomeDe};Contact|{Base}/de/contact");
    }

    [Test]
    public async Task GermanOverviewAndPost_UseTheGermanTrail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartLocalizedAsync(ct);

        var overview = await HeadSite.HeadAsync(host, "/de/posts/", ct: ct);
        var post = await HeadSite.HeadAsync(host, "/de/posts/beitrag-1", ct: ct);

        _ = await Assert.That(HeadSite.Line(overview, "Title")).IsEqualTo("Alle Beiträge");
        _ = await Assert.That(HeadSite.Line(overview, "Kind")).IsEqualTo("Overview");
        _ = await Assert.That(HeadSite.Line(overview, "Url")).IsEqualTo($"{Base}/de/posts/");
        _ = await Assert.That(HeadSite.Line(overview, "Crumbs")).IsEqualTo($"{HomeDe};Alle Beiträge|{Base}/de/posts/");
        _ = await Assert.That(HeadSite.Line(post, "Kind")).IsEqualTo("Article");
        _ = await Assert.That(HeadSite.Line(post, "Desc")).IsEqualTo("Zusammenfassung 1");
        _ = await Assert
            .That(HeadSite.Line(post, "Crumbs"))
            .IsEqualTo($"{HomeDe};Alle Beiträge|{Base}/de/posts/;Beitrag 1|{Base}/de/posts/beitrag-1");
    }

    [Test]
    public async Task GermanTermPage_UsesThePrefixedTrail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartLocalizedAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/de/tags/nachrichten/", ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Kind")).IsEqualTo("TermPage");
        _ = await Assert.That(HeadSite.Line(head, "Lang")).IsEqualTo("de");
        _ = await Assert.That(HeadSite.Line(head, "Url")).IsEqualTo($"{Base}/de/tags/nachrichten/");
        _ = await Assert
            .That(HeadSite.Line(head, "Crumbs"))
            .IsEqualTo($"{HomeDe};Tags|{Base}/de/tags/;nachrichten|{Base}/de/tags/nachrichten/");
    }

    [Test]
    public async Task GermanNotFoundPage_FollowsThePrefixLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartLocalizedAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/de/no-such-page", ct: ct);

        _ = await Assert.That(head).IsEqualTo(Of("Synthetic Site", "NotFound", lang: "de"));
    }
}
