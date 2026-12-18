namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Localization;

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

public class AdminCultureTests
{
    private static async Task<string> PageAsync(
        WebApplication app,
        string? acceptLanguage,
        CancellationToken ct,
        string path = "/admin"
    )
    {
        ct.ThrowIfCancellationRequested();
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (acceptLanguage is not null)
        {
            _ = request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        using var response = await client.SendAsync(request, ct);
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(ct));
    }

    [Test]
    [Arguments("de", "de", "Willkommen in der ForgeCMS-Administration.")]
    [Arguments("de-AT,en;q=0.5", "de", "Willkommen in der ForgeCMS-Administration.")]
    [Arguments("fr;q=0.9, de;q=0.8", "de", "Willkommen in der ForgeCMS-Administration.")]
    [Arguments("en", "en", "Welcome to the ForgeCMS admin.")]
    [Arguments(null, "en", "Welcome to the ForgeCMS admin.")]
    [Arguments("fr", "en", "Welcome to the ForgeCMS admin.")]
    [Arguments("*", "en", "Welcome to the ForgeCMS admin.")]
    [Arguments("de;q=0, en", "en", "Welcome to the ForgeCMS admin.")]
    public async Task Page_FollowsAcceptLanguage(string? header, string lang, string text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);

        var html = await PageAsync(app, header, ct);

        _ = await Assert.That(html).Contains($"<html lang=\"{lang}\">");
        _ = await Assert.That(html).Contains(text);
    }

    [Test]
    [Arguments(";;;")]
    [Arguments("de;q=")]
    [Arguments("de;q=abc,,,")]
    [Arguments("\u00fc\u00e4\u00f6")]
    [Arguments("xx-NOTACULTURE-123456789")]
    [Arguments("fr, es, it, nl, de")]
    public async Task Page_MalformedOrUnsupportedHeader_FallsBackToEnglish(string header, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);

        var html = await PageAsync(app, header, ct);

        _ = await Assert.That(html).Contains("<html lang=\"en\">");
        _ = await Assert.That(html).Contains("Welcome to the ForgeCMS admin.");
    }

    [Test]
    public async Task Page_UsesOnlyTheHeader_NotCookieOrQuery(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri("/admin?culture=de&ui-culture=de", UriKind.Relative)
        );
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Dde%7Cuic%3Dde");

        using var response = await client.SendAsync(request, ct);
        var html = await response.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(html).Contains("<html lang=\"en\">");
    }

    [Test]
    public async Task Page_ReconnectTextsAreLocalized(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);

        var html = await PageAsync(app, "de", ct);

        _ = await Assert.That(html).Contains("Die Verbindung zum Server ist unterbrochen.");
        _ = await Assert
            .That(html)
            .Contains(
                "Versuch <span id=\"components-reconnect-current-attempt\"></span> von <span id=\"components-reconnect-max-retries\"></span>; n\u00e4chster Versuch in <span id=\"components-seconds-to-next-attempt\"></span> Sekunden."
            );
        _ = await Assert.That(html).Contains("Administration neu laden");
    }

    [Test]
    public async Task Page_EnglishReconnectTextsAreUnchanged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);

        var html = await PageAsync(app, null, ct);

        _ = await Assert.That(html).Contains("Connection to the server lost. Reconnecting...");
        _ = await Assert
            .That(html)
            .Contains(
                "Attempt <span id=\"components-reconnect-current-attempt\"></span> of <span id=\"components-reconnect-max-retries\"></span>; next attempt in <span id=\"components-seconds-to-next-attempt\"></span> seconds."
            );
        _ = await Assert.That(html).Contains("Reload the admin");
    }

    [Test]
    public async Task SupportedCultures_OnlyEnglish_IgnoresGerman(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            o =>
            {
                AdminHost.RequireAdminRole(o);
                o.SupportedCultures.Clear();
                o.SupportedCultures.Add("en");
            },
            "/admin",
            ct
        );

        var html = await PageAsync(app, "de", ct);

        _ = await Assert.That(html).Contains("<html lang=\"en\">");
    }

    [Test]
    public async Task SupportedCultures_WithoutEnglish_StillIncludesEnglish(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            o =>
            {
                AdminHost.RequireAdminRole(o);
                o.SupportedCultures.Clear();
                o.SupportedCultures.Add("de");
            },
            "/admin",
            ct
        );

        _ = await Assert.That(await PageAsync(app, "en", ct)).Contains("<html lang=\"en\">");
        _ = await Assert.That(await PageAsync(app, "de", ct)).Contains("<html lang=\"de\">");
    }

    [Test]
    public async Task SupportedCultures_HostAddedCulture_IsSelectedAndFallsBackToEnglishTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            o =>
            {
                AdminHost.RequireAdminRole(o);
                o.SupportedCultures.Add("fr");
            },
            "/admin",
            ct
        );

        var html = await PageAsync(app, "fr-FR", ct);

        _ = await Assert.That(html).Contains("<html lang=\"fr\">");
        _ = await Assert.That(html).Contains("Welcome to the ForgeCMS admin.");
    }

    [Test]
    public async Task Options_DefaultSupportedCultures_AreEnglishAndGerman()
    {
        var options = new ForgeCmsAdminOptions();

        _ = await Assert.That(options.SupportedCultures).IsEquivalentTo(["en", "de"]);
    }

    [Test]
    [Arguments("not a culture!")]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("de_DE")]
    [Arguments("en-US-way-too-long-to-be-a-culture-name")]
    public async Task Start_InvalidCultureName_Fails(string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(
                o =>
                {
                    AdminHost.RequireAdminRole(o);
                    o.SupportedCultures.Add(name);
                },
                "/admin",
                ct
            )
        );
    }

    [Test]
    public async Task Start_TooManyCultures_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(
                o =>
                {
                    AdminHost.RequireAdminRole(o);
                    for (var i = 0; i < 40; i++)
                    {
                        o.SupportedCultures.Add("en");
                    }
                },
                "/admin",
                ct
            )
        );
    }

    [Test]
    public async Task HostPipeline_IsNotLocalizedByTheAdmin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAuthHandler>(
                TestAuthHandler.SchemeName,
                null
            );
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        await using var app = builder.Build();
        _ = app.MapForgeCmsAdmin();
        _ = app.MapGet("/host-culture", () =>
            System.Globalization.CultureInfo.CurrentUICulture.Name
            + "|"
            + System.Globalization.CultureInfo.CurrentCulture.Name
        );
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/host-culture", UriKind.Relative));
        request.Headers.Add("Accept-Language", "de");

        using var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(body).DoesNotContain("de");
    }
}
