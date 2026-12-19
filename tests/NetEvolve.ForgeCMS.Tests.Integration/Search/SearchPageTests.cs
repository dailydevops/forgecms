namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SearchPageTests
{
    [Test]
    public async Task Query_ShowsTheHits_NoStore_NoIndex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=NEEDLE+body", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Header("X-Robots-Tag")).IsEqualTo("noindex, nofollow");
        _ = await Assert.That(response.Header("ETag")).IsEmpty();
        _ = await Assert.That(response.Body).Contains("href=\"/posts/post-3\"");
        _ = await Assert.That(response.Body).Contains("data-error=\"none\"");
        _ = await Assert.That(response.Body).Contains("<p class=\"q\">NEEDLE BODY</p>");
    }

    [Test]
    public async Task Hits_AreCheckedAgainstTheRouteIndex_DraftsAndUnknownPathsAreDropped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain("Secret");
        _ = await Assert.That(response.Body).DoesNotContain("Gone");
        _ = await Assert.That(response.Body).DoesNotContain("pages/secret");
        // Ten per page: five public posts remain of the seven candidates.
        _ = await Assert.That(response.Body.Split("class=\"hit\"").Length - 1).IsEqualTo(5);
    }

    [Test]
    public async Task HitsOfADraft_AreNotShown_ForASignedInVisitor_Either(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=needle", h => h["X-Test-User"] = "1", ct);

        _ = await Assert.That(response.Body).DoesNotContain("Secret");
    }

    [Test]
    public async Task EmptyForm_UsesTheNormalCache_UnderAFixedKey(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var first = await host.GetAsync("/search", cancellationToken: ct);
        var second = await host.GetAsync("/search", "q=", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Header("Cache-Control")).StartsWith("public");
        _ = await Assert.That(first.Header("ETag")).IsNotEmpty();
        _ = await Assert.That(first.Header("X-Robots-Tag")).IsEqualTo("noindex, nofollow");
        _ = await Assert.That(first.Body).Contains("data-error=\"Empty\"");
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task ResultPages_AreNeverCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        _ = await host.GetAsync("/search", "q=%01", cancellationToken: ct);
        _ = await host.GetAsync("/search", "q=%01", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(4);
    }

    [Test]
    public async Task Head_AnswersWithHeadersAndNoBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.SendAsync("HEAD", "/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Header("X-Robots-Tag")).IsEqualTo("noindex, nofollow");
        _ = await Assert.That(response.Body).IsEmpty();
    }

    [Test]
    public async Task Post_IsNotAllowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.SendAsync("POST", "/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(405);
    }

    [Test]
    [Arguments("q=a&q=b")]
    [Arguments("q=a&Q=b")]
    [Arguments("q=a&page=1&page=2")]
    [Arguments("q=a&page=abc")]
    [Arguments("page=abc")]
    [Arguments("q=a&page=")]
    [Arguments("q=a&page=1.5")]
    [Arguments("q=a&page=%201")]
    [Arguments("q=a&page=0x10")]
    public async Task RepeatedOrNonNumericParameters_Answer404(string query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).DoesNotContain("data-error");
    }

    [Test]
    [Arguments("0")]
    [Arguments("101")]
    [Arguments("-1")]
    [Arguments("%2B7000")]
    [Arguments("99999999999999999999999999")]
    [Arguments("-99999999999999999999999999")]
    public async Task PageOutsideOneToHundred_ShowsTheInvalidPagingMessage(string page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", $"q=needle&page={page}", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Body).Contains("data-error=\"InvalidPaging\"");
        _ = await Assert.That(response.Body).DoesNotContain("class=\"hit\"");
    }

    [Test]
    public async Task PageBeyondTheEnd_ShowsAnEmptyListWithTheBackLink(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=needle&page=7", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("data-error=\"none\"");
        _ = await Assert.That(response.Body).DoesNotContain("class=\"hit\"");
        _ = await Assert.That(response.Body).Contains("class=\"prev\" href=\"/search?q=NEEDLE\"");
    }

    [Test]
    public async Task Paging_LinksKeepTheNormalizedQueryEncoded_AndNoPageParameterOnTheFirstPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct, pages: StandardSite.Pages(25), posts: 25);

        var first = await host.GetAsync("/search", "q=Needle%C2%A0%21body", cancellationToken: ct);
        var second = await host.GetAsync("/search", "q=needle+body&page=2", cancellationToken: ct);
        var third = await host.GetAsync("/search", "q=needle+body&page=3", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("data-total=\"25\"");
        _ = await Assert.That(first.Body).Contains("data-pages=\"3\"");
        _ = await Assert.That(first.Body.Split("class=\"hit\"").Length - 1).IsEqualTo(10);
        _ = await Assert.That(first.Body).Contains("class=\"next\" href=\"/search?q=NEEDLE%20BODY&amp;page=2\"");
        _ = await Assert.That(first.Body).DoesNotContain("class=\"prev\"");
        _ = await Assert.That(second.Body).Contains("class=\"prev\" href=\"/search?q=NEEDLE%20BODY\"");
        _ = await Assert.That(second.Body).Contains("class=\"next\" href=\"/search?q=NEEDLE%20BODY&amp;page=3\"");
        _ = await Assert.That(third.Body.Split("class=\"hit\"").Length - 1).IsEqualTo(5);
        _ = await Assert.That(third.Body).DoesNotContain("class=\"next\"");
    }

    [Test]
    public async Task TooLongQuery_AndTooLongTerm_AreRejected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var longQuery = await host.GetAsync("/search", "q=" + new string('a', 201), cancellationToken: ct);
        var longTerm = await host.GetAsync("/search", "q=" + new string('a', 65), cancellationToken: ct);

        _ = await Assert.That(longQuery.Body).Contains("data-error=\"TooLong\"");
        _ = await Assert.That(longTerm.Body).Contains("data-error=\"TermTooLong\"");
        _ = await Assert.That(longQuery.Header("Cache-Control")).IsEqualTo("no-store");
    }

    [Test]
    public async Task HugeQueryString_IsRejectedWithoutWork(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=" + new string('a', 100_000), cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("data-error=\"TooLong\"");
        _ = await Assert.That(response.Body.Length).IsLessThan(5000);
    }

    [Test]
    [Arguments("q=a+b+c+d+e+f+g+h+i", "TooManyTerms")]
    [Arguments("q=a%01b", "InvalidCharacters")]
    [Arguments("q=a%00b", "InvalidCharacters")]
    [Arguments("q=%20%20%20", "Empty")]
    [Arguments("q=%3F%21", "Empty")]
    public async Task RejectedQuery_Answers200WithTheMessage_NoStore_NoResults(
        string query,
        string error,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Header("X-Robots-Tag")).IsEqualTo("noindex, nofollow");
        _ = await Assert.That(response.Body).Contains($"data-error=\"{error}\"");
        _ = await Assert.That(response.Body).DoesNotContain("class=\"hit\"");
        _ = await Assert.That(response.Body).Contains("<p class=\"q\"></p>");
    }
}
