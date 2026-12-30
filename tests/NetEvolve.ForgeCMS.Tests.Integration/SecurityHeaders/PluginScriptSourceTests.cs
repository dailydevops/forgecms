namespace NetEvolve.ForgeCMS.Tests.Integration.SecurityHeaders;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

public class PluginScriptSourceTests
{
    [Test]
    public async Task PluginScriptAndFrameSource_AreSentInThePolicy(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        _ = builder.WebHost.UseTestServer();
        _ = builder.Host.UseDefaultServiceProvider(o => o.ValidateOnBuild = o.ValidateScopes = false);
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddForgeCmsTheme<TestTheme>()
            .AddForgeCmsPlugin<GiscusLikePlugin>();
        await using var app = builder.Build();
        _ = app.UseForgeCmsSecurityHeaders();
        await app.StartAsync(ct);

        var context = await app.GetTestServer().SendAsync(c => c.Request.Path = "/", ct);
        var policy = context.Response.Headers["Content-Security-Policy"].ToString();

        _ = await Assert.That(policy).Contains("script-src 'self' https://giscus.app;");
        _ = await Assert.That(policy).Contains("frame-src 'self' https://giscus.app;");
        _ = await Assert.That(policy).Contains("style-src 'self';");
        _ = await Assert.That(policy).Contains("default-src 'self';");
        _ = await Assert.That(policy).Contains("form-action 'self';");
        _ = await Assert.That(policy).DoesNotContain("unsafe-inline");
        await app.StopAsync(ct);
    }
}
