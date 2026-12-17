namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Net;

/// <summary>Admin authorization, draft preview, traversal, security headers and compression through the AppHost.</summary>
[NotInParallel("EndToEnd")] // one site start at a time: each start builds the sample and a 2-core runner is easily starved
public class SecurityTests
{
    private const string Canary = "CANARY-OUTSIDE-THE-CONTENT-ROOT";

    [Test]
    public async Task Admin_Anonymous_IsRefusedForExistingAndMissingAddresses(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);

        foreach (var path in new[] { "/cms", "/cms/", "/cms/content", "/cms/no-such-page", "/cms/a/b/c" })
        {
            using var response = await site.GetAsync(path, cancellationToken);

            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            _ = await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEmpty();
        }
    }

    [Test]
    public async Task Admin_WithTheDevelopmentUser_IsServedUncached(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Development");
        await site.StartAsync(cancellationToken);

        using var response = await site.GetAsync("/cms/", cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
    }

    [Test]
    public async Task Draft_ForTheAuthenticatedAdmin_IsShownUncached_AnonymousProductionAnswers404(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var development = new E2ESite("Development");
        await development.StartAsync(cancellationToken);
        await using var production = new E2ESite("Production");
        await production.StartAsync(cancellationToken);

        using var preview = await development.GetAsync("/secret", cancellationToken);
        using var anonymous = await production.GetAsync("/secret", cancellationToken);

        var body = await preview.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(preview.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(body).Contains("Draft body marker.");
        _ = await Assert.That(preview.Headers.CacheControl?.NoStore).IsTrue();
        _ = await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert
            .That(await anonymous.Content.ReadAsStringAsync(cancellationToken))
            .DoesNotContain("Draft body marker.");
    }

    [Test]
    [Arguments("Production")]
    [Arguments("Development")]
    public async Task Traversal_AsRawRequestTarget_NeverReturnsFilesOutsideTheContentRoot(
        string environment,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite(environment);
        await site.StartAsync(cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(site.Base, "canary.txt"), Canary, cancellationToken);
        string[] targets =
        [
            "/../canary.txt",
            "/media/../../canary.txt",
            "/media/../canary.txt",
            "/%2e%2e/canary.txt",
            "/%2E%2E/canary.txt",
            "/media/%2e%2e/%2e%2e/canary.txt",
            "/..%2fcanary.txt",
            "/media/..%2f..%2fcanary.txt",
            "/media/%2e%2e%2f%2e%2e%2fcanary.txt",
            "/team/..%5ccanary.txt",
            "/..\\canary.txt",
            "/media/..\\..\\canary.txt",
            "/team/%252e%252e/%252e%252e/canary.txt",
            "/%5c..%5ccanary.txt",
            "//canary.txt",
            "/media//..//..//canary.txt",
            "/media/." + "./canary.txt",
            "/media/%00../canary.txt",
            "/etc/passwd",
            "/media/../../../../../../etc/passwd",
            "/media/%2e%2e%2f%2e%2e%2f%2e%2e%2f%2e%2e%2fetc%2fpasswd",
            "/" + Base64Path(site.Base) + "/canary.txt",
            "/forgecms.yaml",
            "/pages/about.md",
            "/media/../forgecms.yaml",
        ];

        foreach (var target in targets)
        {
            var response = await site.RawGetAsync(target, cancellationToken);

            _ = await Assert.That(response.Status).IsLessThan(500);
            _ = await Assert.That(response.Body).DoesNotContain(Canary);
            _ = await Assert.That(response.Body).DoesNotContain("collections:");
            _ = await Assert.That(response.Body).DoesNotContain("root:x:");
        }

        // A traversal that would land on the absolute path of the canary is refused as well.
        var absolute = await site.RawGetAsync("/" + Path.Combine(site.Base, "canary.txt"), cancellationToken);
        _ = await Assert.That(absolute.Status).IsLessThan(500);
        _ = await Assert.That(absolute.Body).DoesNotContain(Canary);
    }

    private static string Base64Path(string path) =>
        Uri.EscapeDataString(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(path)));

    [Test]
    public async Task SecurityHeaders_ArePresentOn200_404_Redirect_And_401(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);

        foreach (
            var (path, status) in new[]
            {
                ("/", HttpStatusCode.OK),
                ("/nosuch", HttpStatusCode.NotFound),
                ("/about/", HttpStatusCode.MovedPermanently),
                ("/team", HttpStatusCode.MovedPermanently),
                ("/cms", HttpStatusCode.Unauthorized),
            }
        )
        {
            using var response = await site.GetAsync(path, cancellationToken);

            _ = await Assert.That(response.StatusCode).IsEqualTo(status);
            var csp = string.Join(';', response.Headers.GetValues("Content-Security-Policy"));
            _ = await Assert.That(csp).Contains("default-src 'self'");
            _ = await Assert.That(csp).DoesNotContain("unsafe-inline");
            _ = await Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single()).IsEqualTo("nosniff");
            _ = await Assert.That(response.Headers.Contains("Referrer-Policy")).IsTrue();
        }
    }

    [Test]
    public async Task Compression_PublicPageIsCompressed_AuthorizedAndAdminResponsesAreNot(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var production = new E2ESite("Production");
        await production.StartAsync(cancellationToken);
        await using var development = new E2ESite("Development");
        await development.StartAsync(cancellationToken);
        var gzip = ("Accept-Encoding", "gzip, br");

        using var publicPage = await production.GetAsync("/", cancellationToken, gzip);
        using var withAuthorization = await production.GetAsync(
            "/",
            cancellationToken,
            gzip,
            ("Authorization", "Bearer synthetic-token")
        );
        using var authenticatedPage = await development.GetAsync("/", cancellationToken, gzip);
        using var admin = await development.GetAsync("/cms/", cancellationToken, gzip);

        _ = await Assert.That(publicPage.Content.Headers.ContentEncoding).IsNotEmpty();
        _ = await Assert.That(publicPage.Headers.Vary.Contains("Accept-Encoding")).IsTrue();
        _ = await Assert.That(withAuthorization.Content.Headers.ContentEncoding).IsEmpty();
        _ = await Assert.That(authenticatedPage.Content.Headers.ContentEncoding).IsEmpty();
        _ = await Assert.That(admin.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(admin.Content.Headers.ContentEncoding).IsEmpty();
    }
}
