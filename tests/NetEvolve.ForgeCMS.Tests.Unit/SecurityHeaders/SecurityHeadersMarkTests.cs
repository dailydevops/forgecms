namespace NetEvolve.ForgeCMS.Tests.Unit.SecurityHeaders;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.SecurityHeaders;

public class SecurityHeadersMarkTests
{
    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    [Test]
    public async Task InvokeAsync_SetsTheMarkBeforeTheNextMiddlewareRuns(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var seen = false;
        var middleware = new SecurityHeadersMiddleware(
            ctx =>
            {
                seen = ctx.Items[ForgeCmsHttpContextItems.SecurityHeadersApplied] is true;
                return Task.CompletedTask;
            },
            Options.Create(new SecurityHeaderOptions()),
            new Environment(),
            NullLogger<SecurityHeadersMiddleware>.Instance
        );

        await middleware.InvokeAsync(new DefaultHttpContext());

        _ = await Assert.That(seen).IsTrue();
    }
}
