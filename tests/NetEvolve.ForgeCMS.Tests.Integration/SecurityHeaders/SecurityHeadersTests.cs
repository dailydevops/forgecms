namespace NetEvolve.ForgeCMS.Tests.Integration.SecurityHeaders;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SecurityHeadersTests
{
    private const string DefaultPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; "
        + "base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private static readonly string[] _names =
    [
        "Content-Security-Policy",
        "X-Content-Type-Options",
        "Referrer-Policy",
        "Strict-Transport-Security",
    ];

    // The CMS test host speaks plain HTTP, so HSTS must be absent there.
    private static async Task AssertFullSetAsync(RoutingResponse response, bool https = true)
    {
        _ = await Assert.That(response.Headers["Content-Security-Policy"].Count).IsEqualTo(1);
        _ = await Assert.That(response.Header("Content-Security-Policy")).IsEqualTo(DefaultPolicy);
        _ = await Assert.That(response.Headers["X-Content-Type-Options"].Count).IsEqualTo(1);
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        _ = await Assert.That(response.Headers["Referrer-Policy"].Count).IsEqualTo(1);
        _ = await Assert.That(response.Header("Referrer-Policy")).IsEqualTo("strict-origin-when-cross-origin");
        if (https)
        {
            _ = await Assert.That(response.Headers["Strict-Transport-Security"].Count).IsEqualTo(1);
            _ = await Assert
                .That(response.Header("Strict-Transport-Security"))
                .IsEqualTo("max-age=31536000; includeSubDomains");
        }
        else
        {
            _ = await Assert.That(response.Headers.ContainsKey("Strict-Transport-Security")).IsFalse();
        }
    }

    [Test]
    public async Task Default_SendsTheExactStrictHeaderSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            pipeline: app => app.Run(c => c.Response.WriteAsync("<html></html>", ct)),
            cancellationToken: ct
        );

        await AssertFullSetAsync(await host.SendAsync("GET", "/", cancellationToken: ct));
    }

    [Test]
    public async Task DefaultPolicy_HasNoUnsafeWildcardOrDataSourceForScripts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(cancellationToken: ct);

        var policy = (await host.SendAsync("GET", "/", cancellationToken: ct)).Header("Content-Security-Policy");

        var directives = policy.Split("; ").ToDictionary(d => d.Split(' ')[0], d => d);
        _ = await Assert.That(policy).DoesNotContain("'unsafe-inline'");
        _ = await Assert.That(policy).DoesNotContain("'unsafe-eval'");
        _ = await Assert.That(policy).DoesNotContain("*");
        _ = await Assert.That(policy).DoesNotContain("nonce");
        _ = await Assert.That(directives["script-src"]).IsEqualTo("script-src 'self'");
        _ = await Assert.That(directives["object-src"]).IsEqualTo("object-src 'none'");
        _ = await Assert.That(directives["base-uri"]).IsEqualTo("base-uri 'self'");
        _ = await Assert.That(directives["frame-ancestors"]).IsEqualTo("frame-ancestors 'none'");
        _ = await Assert.That(directives["form-action"]).IsEqualTo("form-action 'self'");
    }

    [Test]
    public async Task CmsResponses_AllKinds_CarryTheFullSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            endpoints: app => _ = app.UseForgeCmsSecurityHeaders(),
            cancellationToken: ct
        );

        var responses = new[]
        {
            (200, await host.GetAsync("/about", cancellationToken: ct)),
            (404, await host.GetAsync("/nothing", cancellationToken: ct)),
            (405, await host.SendAsync("POST", "/about", cancellationToken: ct)),
            (301, await host.GetAsync("/about/", cancellationToken: ct)),
            (200, await host.SendAsync("HEAD", "/about", cancellationToken: ct)),
        };

        foreach (var (status, response) in responses)
        {
            _ = await Assert.That(response.Status).IsEqualTo(status);
            await AssertFullSetAsync(response, https: false);
        }
    }

    [Test]
    public async Task CmsServerError_CarriesTheFullSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            endpoints: app => _ = app.UseForgeCmsSecurityHeaders(),
            cancellationToken: ct
        );
        host.Parts.CountingStore.Fault = _ => new InvalidOperationException("boom");

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        await AssertFullSetAsync(response, https: false);
    }

    [Test]
    public async Task ExceptionHandler_Answer500_CarriesTheFullSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            pipeline: app =>
            {
                _ = app.UseExceptionHandler(h =>
                    h.Run(c =>
                    {
                        c.Response.StatusCode = 500;
                        return Task.CompletedTask;
                    })
                );
                app.Run(_ => throw new InvalidOperationException("boom"));
            },
            cancellationToken: ct
        );

        var response = await host.SendAsync("GET", "/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        await AssertFullSetAsync(response);
    }

    [Test]
    public async Task ResponseClearedByAnotherComponent_StillCarriesTheFullSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            pipeline: app =>
                app.Run(c =>
                {
                    c.Response.Headers.Clear();
                    c.Response.StatusCode = 418;
                    return c.Response.WriteAsync("x", ct);
                }),
            cancellationToken: ct
        );

        var response = await host.SendAsync("GET", "/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(418);
        await AssertFullSetAsync(response);
    }

    [Test]
    public async Task ExistingHeader_IsKeptAndWarnedOnce_OthersAreStillSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            pipeline: app =>
                app.Run(c =>
                {
                    c.Response.Headers["Content-Security-Policy"] = "default-src 'none'";
                    return Task.CompletedTask;
                }),
            cancellationToken: ct
        );

        var response = await host.SendAsync("GET", "/", cancellationToken: ct);

        _ = await Assert.That(response.Headers["Content-Security-Policy"].Count).IsEqualTo(1);
        _ = await Assert.That(response.Header("Content-Security-Policy")).IsEqualTo("default-src 'none'");
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        var warnings = host.Logs.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(1);
        _ = await Assert.That(warnings[0].Message).Contains("Content-Security-Policy");
    }

    [Test]
    public async Task UsedTwice_NeverDuplicatesAHeader(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            pipeline: app => _ = app.UseForgeCmsSecurityHeaders(),
            cancellationToken: ct
        );

        var response = await host.SendAsync("GET", "/", cancellationToken: ct);

        foreach (var name in _names)
        {
            _ = await Assert.That(response.Headers[name].Count).IsEqualTo(1);
        }
    }

    [Test]
    public async Task AddedSource_ExtendsTheDirective_AndKeepsTheRest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            o =>
            {
                o.ImageSources.Add("https://img.example");
                o.ScriptSources.Add("https://cdn.example");
                o.ConnectSources.Add("wss://live.example");
            },
            cancellationToken: ct
        );

        var policy = (await host.SendAsync("GET", "/", cancellationToken: ct)).Header("Content-Security-Policy");

        _ = await Assert.That(policy).Contains("script-src 'self' https://cdn.example;");
        _ = await Assert.That(policy).Contains("img-src 'self' data: https://img.example;");
        _ = await Assert.That(policy).Contains("connect-src 'self' wss://live.example;");
        _ = await Assert
            .That(policy)
            .Contains("object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'");
        _ = await Assert.That(host.Logs.Entries.Any(e => e.Level >= LogLevel.Warning)).IsFalse();
    }

    [Test]
    public async Task OperatorChosenLegalKeywordSource_IsAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            o => o.StyleSources.Add("'unsafe-inline'"),
            cancellationToken: ct
        );

        var policy = (await host.SendAsync("GET", "/", cancellationToken: ct)).Header("Content-Security-Policy");

        _ = await Assert.That(policy).Contains("style-src 'self' 'unsafe-inline';");
    }

    [Test]
    [Arguments("https://a.example; script-src *")]
    [Arguments("https://a.example, https://b.example")]
    [Arguments("https://a.example\r\nX-Injected: 1")]
    [Arguments("https://a.example\nX-Injected: 1")]
    [Arguments("https://a.example 'unsafe-eval'")]
    [Arguments("https://a.example\t*")]
    [Arguments("https://a.example\0")]
    [Arguments("https://a.example\u2028x")]
    [Arguments("")]
    [Arguments(" ")]
    public async Task InvalidSource_IsIgnoredWithSanitizedWarning(string source, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(
            o =>
            {
                o.ScriptSources.Add(source);
                o.ImageSources.Add(source);
            },
            cancellationToken: ct
        );

        var response = await host.SendAsync("GET", "/", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Security-Policy")).IsEqualTo(DefaultPolicy);
        _ = await Assert.That(response.Headers.ContainsKey("X-Injected")).IsFalse();
        var warnings = host.Logs.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(2);
        foreach (var warning in warnings)
        {
            _ = await Assert.That(warning.Message.Any(c => char.IsControl(c) || c is '\u2028')).IsFalse();
        }
    }

    [Test]
    public async Task NothingFromTheRequest_FlowsIntoHeaderValues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(cancellationToken: ct);

        var baseline = await host.SendAsync("GET", "/", cancellationToken: ct);
        var hostile = await host.SendAsync(
            "GET",
            "/evil-path'; script-src *",
            headers: h =>
            {
                h.Host = "evil.example; script-src *";
                h.Referer = "https://evil.example/'unsafe-inline'";
                h["Origin"] = "https://evil.example";
                h["X-Forwarded-Host"] = "evil.example";
                h["User-Agent"] = "nonce-abc; default-src *";
            },
            cancellationToken: ct
        );

        foreach (var name in _names)
        {
            _ = await Assert.That(hostile.Header(name)).IsEqualTo(baseline.Header(name));
        }
    }

    [Test]
    public async Task Hsts_IsNeverSentOnPlainHttp_ButOtherHeadersAre(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(cancellationToken: ct);

        var response = await host.SendAsync("GET", "/", scheme: "http", cancellationToken: ct);

        _ = await Assert.That(response.Headers.ContainsKey("Strict-Transport-Security")).IsFalse();
        _ = await Assert.That(response.Header("Content-Security-Policy")).IsEqualTo(DefaultPolicy);
    }

    [Test]
    public async Task Hsts_IsNotSentInDevelopment_EvenOnHttps(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SecurityHeadersHost.StartAsync(environment: "Development", cancellationToken: ct);

        var response = await host.SendAsync("GET", "/", cancellationToken: ct);

        _ = await Assert.That(response.Headers.ContainsKey("Strict-Transport-Security")).IsFalse();
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
    }

    [Test]
    public async Task UseForgeCmsSecurityHeaders_NullApp_Throws()
    {
        IApplicationBuilder? app = null;

        _ = await Assert.That(() => app!.UseForgeCmsSecurityHeaders()).Throws<ArgumentNullException>();
    }
}
