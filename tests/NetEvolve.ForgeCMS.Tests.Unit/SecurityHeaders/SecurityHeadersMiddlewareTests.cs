namespace NetEvolve.ForgeCMS.Tests.Unit.SecurityHeaders;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.SecurityHeaders;

public class SecurityHeadersMiddlewareTests
{
    private const string DefaultPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; "
        + "base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Sink : ILogger<SecurityHeadersMiddleware>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Add(formatter(state, exception));
    }

    // The default response feature never starts; this one keeps the callbacks so that a test can start the response.
    private sealed class Starting : HttpResponseFeature
    {
        private readonly List<(Func<object, Task>, object)> _callbacks = [];

        public override void OnStarting(Func<object, Task> callback, object state) => _callbacks.Add((callback, state));

        public async Task StartAsync()
        {
            foreach (var (callback, state) in _callbacks)
            {
                await callback(state);
            }
        }
    }

    private static async Task<(IHeaderDictionary Headers, Sink Log)> RunAsync(
        Action<SecurityHeaderOptions>? configure = null,
        string environment = "Production",
        string scheme = "https",
        Action<IHeaderDictionary>? prepared = null
    )
    {
        var options = new SecurityHeaderOptions();
        configure?.Invoke(options);
        var log = new Sink();
        var feature = new Starting();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(feature);
        context.Request.Scheme = scheme;
        var middleware = new SecurityHeadersMiddleware(
            c =>
            {
                prepared?.Invoke(c.Response.Headers);
                return Task.CompletedTask;
            },
            Options.Create(options),
            new Environment(environment),
            log
        );

        await middleware.InvokeAsync(context);
        await feature.StartAsync();
        return (context.Response.Headers, log);
    }

    [Test]
    public async Task Defaults_SetTheExactHeaders()
    {
        var (headers, log) = await RunAsync();

        _ = await Assert.That(headers.ContentSecurityPolicy.ToString()).IsEqualTo(DefaultPolicy);
        _ = await Assert.That(headers.XContentTypeOptions.ToString()).IsEqualTo("nosniff");
        _ = await Assert.That(headers["Referrer-Policy"].ToString()).IsEqualTo("strict-origin-when-cross-origin");
        _ = await Assert
            .That(headers.StrictTransportSecurity.ToString())
            .IsEqualTo("max-age=31536000; includeSubDomains");
        _ = await Assert.That(log.Messages).IsEmpty();
    }

    [Test]
    [Arguments("Development", "https")]
    [Arguments("Production", "http")]
    public async Task StrictTransportSecurity_IsNotSentInDevelopmentOrOverHttp(string environment, string scheme)
    {
        var (headers, _) = await RunAsync(environment: environment, scheme: scheme);

        _ = await Assert.That(headers.ContainsKey("Strict-Transport-Security")).IsFalse();
        _ = await Assert.That(headers.ContentSecurityPolicy.ToString()).IsEqualTo(DefaultPolicy);
    }

    [Test]
    public async Task AddedSources_ExtendTheirDirective()
    {
        var (headers, _) = await RunAsync(o =>
        {
            o.DefaultSources.Add("https://d.test");
            o.ScriptSources.Add("https://s.test");
            o.StyleSources.Add("https://c.test");
            o.ImageSources.Add("https://i.test");
            o.FontSources.Add("https://f.test");
            o.ConnectSources.Add("https://x.test");
            o.MediaSources.Add("https://m.test");
            o.FrameSources.Add("https://r.test");
            o.FormActionSources.Add("https://a.test");
        });

        _ = await Assert
            .That(headers.ContentSecurityPolicy.ToString())
            .IsEqualTo(
                "default-src 'self' https://d.test; script-src 'self' https://s.test; "
                    + "style-src 'self' https://c.test; img-src 'self' data: https://i.test; "
                    + "font-src 'self' https://f.test; connect-src 'self' https://x.test; "
                    + "media-src 'self' https://m.test; frame-src 'self' https://r.test; "
                    + "object-src 'none'; base-uri 'self'; form-action 'self' https://a.test; frame-ancestors 'none'"
            );
    }

    [Test]
    [Arguments("")]
    [Arguments("https://a.test https://b.test")]
    [Arguments("https://a.test;script-src *")]
    [Arguments("a.test,b.test")]
    [Arguments("a\u0001b")]
    [Arguments(null)]
    public async Task InvalidSource_IsLeftOutAndLogged(string? source)
    {
        var (headers, log) = await RunAsync(o => o.ScriptSources.Add(source!));

        _ = await Assert.That(headers.ContentSecurityPolicy.ToString()).IsEqualTo(DefaultPolicy);
        _ = await Assert.That(log.Messages).HasSingleItem();
        _ = await Assert.That(log.Messages[0]).Contains("script-src");
    }

    [Test]
    public async Task HeaderSetByAnotherComponent_IsKeptAndLogged()
    {
        var (headers, log) = await RunAsync(prepared: h => h.ContentSecurityPolicy = "default-src 'none'");

        _ = await Assert.That(headers.ContentSecurityPolicy.ToString()).IsEqualTo("default-src 'none'");
        _ = await Assert.That(headers.XContentTypeOptions.ToString()).IsEqualTo("nosniff");
        _ = await Assert.That(log.Messages).HasSingleItem();
        _ = await Assert.That(log.Messages[0]).Contains("Content-Security-Policy");
    }
}
