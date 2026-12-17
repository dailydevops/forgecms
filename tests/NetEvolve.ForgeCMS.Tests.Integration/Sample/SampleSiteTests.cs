namespace NetEvolve.ForgeCMS.Tests.Integration.Sample;

using System.Net;
using System.Text.RegularExpressions;

public partial class SampleSiteTests
{
    private static Uri Rel(string path) => new(path, UriKind.Relative);

    [GeneratedRegex("<img[^>]*src=\"([^\"]*)\"")]
    private static partial Regex ImageSource();

    [Test]
    public async Task Start_OutsideDevelopmentWithDevelopmentAuthEnabled_Fails(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production", ("Sample:DevelopmentAuth:Enabled", "true"));

        _ = await Assert.That(() => factory.CreateClient()).Throws<InvalidOperationException>();
    }

    [Test]
    [NotInParallel] // sets a process-wide environment variable
    public async Task Start_OutsideDevelopmentWithDevelopmentAuthFromEnvironmentVariable_Fails(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string variable = "Sample__DevelopmentAuth__Enabled";
        Environment.SetEnvironmentVariable(variable, "true");
        try
        {
            await using var factory = new SampleSiteFactory("Staging");

            _ = await Assert.That(() => factory.CreateClient()).Throws<InvalidOperationException>();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Test]
    public async Task Admin_InProductionWithoutDevelopmentAuth_IsRefused(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Rel("/cms"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Draft_InProduction_AnswersLikeAnUnknownAddress(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production");
        using var client = factory.CreateClient();

        using var draft = await client.GetAsync(Rel("/docs/draft-notes"), cancellationToken);
        using var unknown = await client.GetAsync(Rel("/docs/no-such-page"), cancellationToken);

        _ = await Assert.That(draft.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // The not-found page names the requested address; apart from that both answers are identical.
        var draftBody = (await draft.Content.ReadAsStringAsync(cancellationToken)).Replace(
            "draft-notes",
            "no-such-page",
            StringComparison.Ordinal
        );
        _ = await Assert.That(draftBody).IsEqualTo(await unknown.Content.ReadAsStringAsync(cancellationToken));
    }

    [Test]
    public async Task Draft_InDevelopmentWithDevUser_IsShown(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Development");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Rel("/docs/draft-notes"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task PublicPage_CarriesSecurityHeaders(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Rel("/"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Headers.Contains("Content-Security-Policy")).IsTrue();
        _ = await Assert.That(response.Headers.Contains("X-Content-Type-Options")).IsTrue();
        _ = await Assert.That(response.Headers.Contains("Referrer-Policy")).IsTrue();
    }

    [Test]
    public async Task FolderPage_ImageIsServedAtTheAddressABrowserBuilds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production");
        using var client = factory.CreateClient();
        var pageUri = new Uri(client.BaseAddress!, "/docs/getting-started/");

        var html = await client.GetStringAsync(pageUri, cancellationToken);
        var source = ImageSource().Match(html);
        using var image = await client.GetAsync(new Uri(pageUri, source.Groups[1].Value), cancellationToken);

        _ = await Assert.That(source.Success).IsTrue();
        _ = await Assert.That(image.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(image.Content.Headers.ContentType?.MediaType).IsEqualTo("image/png");
    }

    [Test]
    public async Task Page_WithDirectiveAndCodeBlock_IsRendered(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production");
        using var client = factory.CreateClient();

        var post = await client.GetStringAsync(Rel("/posts/hello-forgecms"), cancellationToken);
        var config = await client.GetStringAsync(Rel("/docs/configuration"), cancellationToken);

        _ = await Assert.That(post).Contains("note");
        _ = await Assert.That(config).Contains("<pre>");
    }

    [Test]
    public async Task ContentRoot_IsBoundFromTheForgeCmsSection(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = Directory.CreateTempSubdirectory("sample-root");
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root.FullName, "forgecms.yaml"),
                "site:\n  title: Other\n  baseUrl: https://example.org\ncollections:\n  - name: pages\n    folder: pages\n    urlPattern: /{path}\n    defaultSlot: PageLayout\n",
                cancellationToken
            );
            _ = Directory.CreateDirectory(Path.Combine(root.FullName, "pages"));
            await File.WriteAllTextAsync(
                Path.Combine(root.FullName, "pages", "only.md"),
                "---\ntitle: Only page\n---\nbody\n",
                cancellationToken
            );
            await using var factory = new SampleSiteFactory("Production", ("ForgeCms:ContentRoot", root.FullName));
            using var client = factory.CreateClient();

            using var response = await client.GetAsync(Rel("/only"), cancellationToken);

            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Test]
    [Arguments("Development", HttpStatusCode.OK)]
    [Arguments("Production", HttpStatusCode.NotFound)]
    public async Task HealthEndpoint_IsExposedOnlyInDevelopment(
        string environment,
        HttpStatusCode expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory(environment);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Rel("/health"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(expected);
    }
}
