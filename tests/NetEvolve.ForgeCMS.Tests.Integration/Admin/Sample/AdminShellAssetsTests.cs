namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Sample;

using System.Net;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>The admin shell works under <c>style-src 'self'; script-src 'self'</c>: own stylesheet, own reconnect element, nothing inline.</summary>
public partial class AdminShellAssetsTests
{
    private static readonly Uri Origin = new("http://localhost/");

    [GeneratedRegex("""<script(?![^>]*\ssrc=)""", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [GeneratedRegex("""<style[\s>]""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleElement();

    [GeneratedRegex("""<[^>]*\sstyle\s*=""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAttribute();

    [GeneratedRegex("""<[^>]*\son[a-z]+\s*=""", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandlerAttribute();

    [GeneratedRegex("""<link[^>]*rel="stylesheet"[^>]*href="([^"]+)"[^>]*>""")]
    private static partial Regex StylesheetLink();

    [GeneratedRegex("""<base href="([^"]+)"[^>]*>""")]
    private static partial Regex BaseHref();

    private static Uri Rel(string path) => new(path, UriKind.Relative);

    private static async Task<string> PageAsync(HttpClient client, string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var response = await client.GetAsync(Rel(path), cancellationToken);
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    [Test]
    [Arguments("/cms")]
    [Arguments("/cms/content")]
    [Arguments("/cms/content/posts/new")]
    [Arguments("/cms/diagnostics")]
    public async Task RenderedPage_HasNoInlineScriptOrStyle(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);

        var html = await PageAsync(client, path, cancellationToken);

        _ = await Assert.That(html).Contains("_framework/blazor.web.js");
        _ = await Assert.That(InlineScript().IsMatch(html)).IsFalse();
        _ = await Assert.That(StyleElement().IsMatch(html)).IsFalse();
        _ = await Assert.That(StyleAttribute().IsMatch(html)).IsFalse();
        _ = await Assert.That(EventHandlerAttribute().IsMatch(html)).IsFalse();
    }

    [Test]
    public async Task Shell_LinksStylesheetThatIsPublicBelowThePrefix(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var authorized = factory.CreateClient();
        authorized.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);
        var html = await PageAsync(authorized, "/cms", cancellationToken);
        var baseUri = new Uri(Origin, BaseHref().Match(html).Groups[1].Value);
        var href = StylesheetLink().Match(html).Groups[1].Value;
        var css = new Uri(baseUri, href);
        using var anonymous = factory.CreateClient();

        using var response = await anonymous.GetAsync(css, cancellationToken);

        _ = await Assert.That(baseUri.AbsolutePath).IsEqualTo("/cms/");
        _ = await Assert.That(css.AbsolutePath).StartsWith("/cms/");
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/css");
        _ = await Assert
            .That(await response.Content.ReadAsStringAsync(cancellationToken))
            .Contains("components-reconnect-modal");
    }

    [Test]
    public async Task Shell_HasTheReconnectElementBlazorLooksFor(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);

        var html = await PageAsync(client, "/cms", cancellationToken);

        _ = await Assert.That(html).Contains("id=\"components-reconnect-modal\"");
        _ = await Assert.That(html).Contains("role=\"status\"");
        _ = await Assert.That(html).Contains("aria-live=\"polite\"");
        _ = await Assert.That(html).Contains("id=\"components-reconnect-current-attempt\"");
        _ = await Assert.That(html).Contains("id=\"components-reconnect-max-retries\"");
        _ = await Assert.That(html).Contains("id=\"components-seconds-to-next-attempt\"");
    }
}
