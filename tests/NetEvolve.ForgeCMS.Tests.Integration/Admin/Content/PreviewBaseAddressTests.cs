namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.Pulse;

public partial class PreviewBaseAddressTests
{
    private const string Prefix = "/cms";

    internal const string SingleLanguage = """
        site:
          title: Test Site
          baseUrl: https://example.org
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    internal const string TwoLanguages = """
        site:
          title: Test Site
          baseUrl: https://example.org
          language: en
          languages: [en, de]
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    internal static async Task<WebApplication> StartAsync(string root, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddFlatFileStore(o => o.ContentRoot = root)
            .AddForgeCmsTheme<TestTheme>();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        _ = builder.Services.AddLogging().AddPulse();
        _ = builder.Services.AddSingleton<IMarkdownRenderer, EchoMarkdownRenderer>();
        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(Prefix);
        await app.StartAsync(ct);
        return app;
    }

    private static async Task<string> SrcdocAsync(WebApplication app, string route, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);
        using var response = await client.GetAsync(new Uri(Prefix + route, UriKind.Relative), ct);
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(ct);
        var match = SrcdocPattern().Match(html);
        _ = await Assert.That(match.Success).IsTrue();
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    [GeneratedRegex("<iframe[^>]*\\ssrcdoc=\"([^\"]*)\"", RegexOptions.None, 1000)]
    private static partial Regex SrcdocPattern();

    [Test]
    public async Task Edit_PageInFolder_PreviewBaseIsThePublicAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(SingleLanguage);
        fixture.Write("pages/gallery/index.md", "---\ntitle: Gallery\n---\n![x](photo.png)");
        await using var app = await StartAsync(fixture.Root, ct);

        var srcdoc = await SrcdocAsync(app, "/content/pages/edit/pages/gallery/index.md", ct);

        _ = await Assert.That(srcdoc).StartsWith("<base href=\"http://localhost/gallery/\">");
        _ = await Assert.That(srcdoc).Contains("photo.png");
    }

    [Test]
    public async Task Edit_TwoLanguages_PreviewBaseIsTheAddressAsTheIndexReturnsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(TwoLanguages);
        fixture.Write("pages/gallery/index.md", "---\ntitle: Gallery\n---\nenglish");
        fixture.Write("de/pages/gallery/index.md", "---\ntitle: Galerie\n---\ndeutsch");
        await using var app = await StartAsync(fixture.Root, ct);

        var english = await SrcdocAsync(app, "/content/pages/edit/pages/gallery/index.md", ct);
        var german = await SrcdocAsync(app, "/content/pages/edit/de/pages/gallery/index.md", ct);
        var index = app.Services.GetRequiredService<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>();
        var indexed = await index.GetAddressAsync(new("de/pages/gallery/index.md"), ct);

        _ = await Assert.That(english).StartsWith("<base href=\"http://localhost/gallery/\">");
        _ = await Assert.That(indexed).IsNotNull();
        _ = await Assert.That(german).StartsWith($"<base href=\"http://localhost{indexed!.Address}\">");
        _ = await Assert.That(indexed.Address).StartsWith("/de/");
    }

    [Test]
    public async Task Edit_Prerender_HasTheFrameOnlyWithTheBase(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(SingleLanguage);
        fixture.Write("pages/gallery/index.md", "---\ntitle: Gallery\n---\n![x](photo.png)");
        await using var app = await StartAsync(fixture.Root, ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(
            new Uri(Prefix + "/content/pages/edit/pages/gallery/index.md", UriKind.Relative),
            ct
        );
        var html = await response.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(Regex.Count(html, "<iframe", RegexOptions.None, TimeSpan.FromSeconds(1))).IsEqualTo(1);
        _ = await Assert.That(html).Contains("srcdoc=\"&lt;base href=&quot;http://localhost/gallery/&quot;&gt;");
    }
}
