namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using System.Net;
using System.Text;
using Deque.AxeCore.Commons;
using Newtonsoft.Json.Linq;

/// <summary>
/// The checkers fail when they must: no browser, no container. The checker answers come from fixed sample files
/// (<c>Samples/</c>), so nothing here depends on a running checker.
/// </summary>
[Category("Quality")]
public class CheckerTests
{
    private static string Sample(string name) => QualityRepo.Sample(name);

    private static TransferredResource Script(string url, long bytes) => new(url, "script", bytes);

    [Test]
    public async Task StripBlazorAttributes_RemovesOnlyBlazorGuidAttributes()
    {
        const string guid = "3f2c9a10-AB12-4cde-9f00-0123456789ab";
        var html =
            $"<h1 _bl_{guid}>t</h1><button class=\"a\" _bl_{guid}=\"\" type=\"button\">b</button>"
            + $"<input _bl_{guid}=\"x\" name=\"n\">"
            + "<p _bl_ data-bl-x=\"1\" _bl_zzz=\"2\" bogus=\"3\">p</p>";

        var stripped = HtmlChecker.StripBlazorAttributes(html);

        _ = await Assert
            .That(stripped)
            .IsEqualTo(
                "<h1>t</h1><button class=\"a\" type=\"button\">b</button><input name=\"n\">"
                    + "<p _bl_ data-bl-x=\"1\" _bl_zzz=\"2\" bogus=\"3\">p</p>"
            );
    }

    [Test]
    public async Task PageWeight_FailsASyntheticPageWithA20KbScript()
    {
        var violations = PageWeightChecker.Check(
            "/synthetic/",
            [new("/synthetic/", "document", 2_000), Script("/assets/app.js", 20 * 1024)]
        );

        _ = await Assert.That(violations).HasSingleItem();
        _ = await Assert.That(violations[0]).Contains("JavaScript").And.Contains("/synthetic/");
    }

    [Test]
    public async Task PageWeight_FailsWhenTheWeightWithoutImagesExceeds60Kb()
    {
        var violations = PageWeightChecker.Check(
            "/heavy/",
            [new("/heavy/", "document", 30 * 1024), new("/theme.css", "stylesheet", 31 * 1024)]
        );

        _ = await Assert.That(violations).HasSingleItem();
        _ = await Assert.That(violations[0]).Contains("page weight");
    }

    [Test]
    public async Task PageWeight_IgnoresImagesAndTheExcludedScriptLibraries()
    {
        var violations = PageWeightChecker.Check(
            "/code/",
            [
                new("/code/", "document", 4_000),
                new("/img/huge.png", "image", 500 * 1024),
                Script("http://localhost/_content/Theme/lib/highlightjs/highlight.min.js", 40 * 1024),
                Script("http://localhost/lib/mermaid.min.js", 40 * 1024),
                Script("http://localhost/theme.js", 1_000),
            ]
        );

        // The two libraries leave both budgets, so this page is within them.
        _ = await Assert.That(violations).IsEmpty();
    }

    [Test]
    public async Task PageWeight_KeepsAPageWithA100KbHighlightScriptWithinTheWeightButFailsAnOwn20KbScript()
    {
        var library = Script("http://localhost/_content/Theme/lib/highlightjs/highlight.min.js", 100 * 1024);
        var document = new TransferredResource("/code/", "document", 4_000);

        _ = await Assert.That(PageWeightChecker.Check("/code/", [document, library])).IsEmpty();

        var violations = PageWeightChecker.Check("/code/", [document, library, Script("/assets/app.js", 20 * 1024)]);

        _ = await Assert.That(violations).HasSingleItem();
        _ = await Assert.That(violations[0]).Contains("JavaScript");
    }

    [Test]
    public async Task PageWeight_AcceptsAPageWithinBothBudgets()
    {
        var violations = PageWeightChecker.Check(
            "/ok/",
            [new("/ok/", "document", 5_000), new("/theme.css", "stylesheet", 9_000), Script("/theme.js", 1_500)]
        );

        _ = await Assert.That(violations).IsEmpty();
    }

    [Test]
    public async Task HtmlChecker_ReportsABrokenPageAsAnErrorAndKeepsTheWarning()
    {
        var result = HtmlChecker.Parse(Sample("nu-checker-broken-html.json"));

        _ = await Assert.That(result.Passed).IsFalse();
        _ = await Assert.That(result.Errors).HasSingleItem();
        _ = await Assert.That(result.Errors[0]).Contains("Stray end tag").And.Contains("4:12");
        _ = await Assert.That(result.Warnings).HasSingleItem();
    }

    [Test]
    public async Task HtmlChecker_PassesWhenThereAreOnlyWarnings()
    {
        var result = HtmlChecker.Parse(Sample("nu-checker-clean-html.json"));

        _ = await Assert.That(result.Passed).IsTrue();
        _ = await Assert.That(result.Warnings).HasSingleItem();
    }

    [Test]
    public async Task HtmlChecker_CallPostsTheHtmlAndYieldsTheCheckersError(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var handler = new FixedResponseHandler(Sample("nu-checker-broken-html.json"));
        using var client = new HttpClient(handler);

        var result = await HtmlChecker.CheckAsync(
            client,
            new Uri("http://checker.invalid:8888/"),
            "<!DOCTYPE html><html><body></div></body></html>",
            cancellationToken
        );

        _ = await Assert.That(result.Passed).IsFalse();
        _ = await Assert.That(handler.Request!.Method).IsEqualTo(HttpMethod.Post);
        _ = await Assert.That(handler.Request.RequestUri!.Query).Contains("out=json");
        _ = await Assert.That(handler.Body).Contains("</div>");
        _ = await Assert.That(handler.ContentType).IsEqualTo("text/html; charset=utf-8");
    }

    [Test]
    public async Task Axe_ReportsAKnownViolation()
    {
        var result = new AxeResult(JObject.Parse(Sample("axe-color-contrast-violation.json")));

        var violations = AxeEvaluator.Evaluate("/synthetic/", result);

        _ = await Assert.That(violations).HasSingleItem();
        _ = await Assert
            .That(violations[0])
            .Contains("color-contrast")
            .And.Contains("/synthetic/")
            .And.Contains(".muted");
    }

    [Test]
    public async Task Axe_AcceptsACleanResult()
    {
        var result = new AxeResult(JObject.Parse(Sample("axe-clean.json")));

        _ = await Assert.That(AxeEvaluator.Evaluate("/synthetic/", result)).IsEmpty();
    }

    private sealed class FixedResponseHandler(string json) : HttpMessageHandler
    {
        internal HttpRequestMessage? Request { get; private set; }

        internal string Body { get; private set; } = string.Empty;

        internal string? ContentType { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            ContentType = request.Content.Headers.ContentType?.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }
    }
}
