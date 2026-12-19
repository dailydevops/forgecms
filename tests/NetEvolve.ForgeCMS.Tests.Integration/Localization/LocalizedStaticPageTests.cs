namespace NetEvolve.ForgeCMS.Tests.Integration.Localization;

using NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

public class LocalizedStaticPageTests
{
    private static Task<StaticHost> StartAsync(CancellationToken ct) =>
        StaticHost.StartAsync(pages: LocalizedSite.Pages(), languages: LocalizedSite.Languages, cancellationToken: ct);

    [Test]
    public async Task StoredPages_LiveAtTheAddressOfTheirLanguage_AndNeverMix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var english = await host.GetAsync("/about", cancellationToken: ct);
        var german = await host.GetAsync("/de/about", cancellationToken: ct);
        var fallback = await host.GetAsync("/de/contact", cancellationToken: ct);
        var plain = await host.GetAsync("/contact", cancellationToken: ct);
        var overview = await host.GetAsync("/de/posts/", cancellationToken: ct);

        _ = await Assert
            .That(host.StoredFiles)
            .IsEquivalentTo([
                "c/about/index.html",
                "c/de/about/index.html",
                "c/de/contact/index.html",
                "c/contact/index.html",
                "o/1/de/posts/index.html",
            ]);
        _ = await Assert.That(english.Body).Contains("English about");
        _ = await Assert.That(german.Body).Contains("Deutsch über");
        _ = await Assert.That(fallback.Body).Contains("English contact");
        _ = await Assert.That(fallback.Body).Contains("href=\"/de/posts/\"");
        _ = await Assert.That(plain.Body).DoesNotContain("href=\"/de/posts/\"");
        _ = await Assert.That(overview.Body).Contains("Beitrag 3");
    }

    [Test]
    public async Task FallbackPage_IsReadBackFromItsOwnFile_WithoutRendering(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);
        var plain = await host.GetAsync("/contact", cancellationToken: ct);
        var first = await host.GetAsync("/de/contact", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var rendersBefore = host.Parts.Counter.Renders;

        var second = await host.GetAsync("/de/contact", cancellationToken: ct);
        var plainAgain = await host.GetAsync("/contact", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(rendersBefore);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(plainAgain.Body).IsEqualTo(plain.Body);
        _ = await Assert.That(first.Body).IsNotEqualTo(plain.Body);
        _ = await Assert
            .That(
                await File.ReadAllTextAsync(Path.Combine(host.Store, "pages", "c", "de", "contact", "index.html"), ct)
            )
            .IsEqualTo(first.Body);
    }

    [Test]
    public async Task UnknownMisspelledOrHostilePrefixes_StoreNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        foreach (
            var path in new[]
            {
                "/DE/contact",
                "/xx/contact",
                "/en/contact",
                "/de/../contact",
                "/..%2fde/contact",
                "/fr/posts/",
            }
        )
        {
            _ = await host.GetAsync(path, cancellationToken: ct);
        }

        _ = await Assert.That(host.StoredFiles).IsEmpty();
    }

    [Test]
    public async Task ADraftTranslation_IsNeverStored_AndTheFallbackIsNotTheDraft(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/de/team", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("English team");
        _ = await Assert.That(response.Body).DoesNotContain("Deutsch team");
        _ = await Assert.That(host.StoredFiles).IsEquivalentTo(["c/de/team/index.html"]);
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Store, "pages", "c", "de", "team", "index.html"), ct))
            .DoesNotContain("Deutsch team");
    }
}
