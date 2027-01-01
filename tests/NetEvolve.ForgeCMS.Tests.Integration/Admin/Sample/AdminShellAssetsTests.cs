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

    [GeneratedRegex("""<script[^>]*type="module"[^>]*src="([^"]+)"[^>]*>""")]
    private static partial Regex ModuleScript();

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

    [GeneratedRegex("""<title[\s>]""", RegexOptions.IgnoreCase)]
    private static partial Regex TitleElement();

    [Test]
    [Arguments("/cms")]
    [Arguments("/cms/content")]
    [Arguments("/cms/content/pages")]
    [Arguments("/cms/content/posts/new")]
    [Arguments("/cms/diagnostics")]
    [Arguments("/cms/assets")]
    [Arguments("/cms/audit")]
    [Arguments("/cms/settings")]
    [Arguments("/cms/migration")]
    public async Task PrerenderedPage_HasExactlyOneTitle(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel(path), cancellationToken);
        var html = await response.Content.ReadAsStringAsync(cancellationToken);

        _ = await Assert.That(html).Contains("<head>");
        _ = await Assert.That(TitleElement().Count(html)).IsEqualTo(1);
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

    // The editor bundle is built by npm; without Node the build skips it and the admin shows the plain textarea.
    private static bool BundleWasBuilt() =>
        File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "NetEvolve.ForgeCMS.Admin.staticwebassets.runtime.json")
            )
            .Contains("\"editor.js\"", StringComparison.Ordinal);

    [Test]
    public async Task Shell_LoadsEditorScriptAndStylesFromTheSameOrigin(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);

        var html = await PageAsync(client, "/cms/content/posts/new", cancellationToken);

        var baseUri = new Uri(Origin, BaseHref().Match(html).Groups[1].Value);
        var script = new Uri(baseUri, ModuleScript().Match(html).Groups[1].Value);
        var styles = StylesheetLink().Matches(html).Select(m => new Uri(baseUri, m.Groups[1].Value)).ToArray();
        _ = await Assert.That(script.AbsolutePath).IsEqualTo("/cms/_content/NetEvolve.ForgeCMS.Admin/editor.js");
        _ = await Assert
            .That(styles.Select(u => u.AbsolutePath))
            .Contains("/cms/_content/NetEvolve.ForgeCMS.Admin/editor.css");
        _ = await Assert.That(styles[0].AbsolutePath).IsEqualTo("/cms/_content/NetEvolve.ForgeCMS.Admin/admin.css");
    }

    // The plain scripts (crop keys, large bodies); no npm needed.
    [Test]
    [Arguments("crop.js")]
    [Arguments("body.js")]
    public async Task Shell_LoadsThePlainScripts_FromTheSameOrigin_Publicly(
        string file,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);
        var html = await PageAsync(client, "/cms", cancellationToken);
        using var anonymous = factory.CreateClient();

        using var response = await anonymous.GetAsync(
            Rel("/cms/_content/NetEvolve.ForgeCMS.Admin/" + file),
            cancellationToken
        );

        _ = await Assert.That(html).Contains($"<script src=\"_content/NetEvolve.ForgeCMS.Admin/{file}\"></script>");
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/javascript");
    }

    [Test]
    [Arguments("editor.js", "text/javascript")]
    [Arguments("editor.css", "text/css")]
    [Arguments("editor.licenses.txt", "text/plain")]
    public async Task EditorBundle_IsServedPublicly_WhenItWasBuilt(
        string file,
        string mediaType,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!BundleWasBuilt())
        {
            Skip.Test("The editor bundle was not built (npm not found).");
        }

        await using var factory = new SampleFactory("Development", true);
        using var anonymous = factory.CreateClient();

        using var response = await anonymous.GetAsync(
            Rel($"/cms/_content/NetEvolve.ForgeCMS.Admin/{file}"),
            cancellationToken
        );

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo(mediaType);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(body.Length).IsGreaterThan(1000);
        if (file == "editor.js")
        {
            _ = await Assert.That(body).StartsWith("/*! Licenses of the bundled packages: editor.licenses.txt */");
        }

        if (file == "editor.licenses.txt")
        {
            _ = await Assert.That(body).Contains("==== @codemirror/view ").And.Contains("==== style-mod ");
            _ = await Assert.That(body).Contains("Permission is hereby granted");
        }
    }
}
