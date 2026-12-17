namespace NetEvolve.ForgeCMS.SecurityHeaders;

using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Sets the security headers on every response in <see cref="HttpResponse.OnStarting(Func{Task})"/>, so they also reach
/// responses that another component prepared or cleared. The values are built once from the validated options and never
/// from the request. A header another component already set is kept.
/// </summary>
internal sealed partial class SecurityHeadersMiddleware
{
    private const string Hsts = "max-age=31536000; includeSubDomains";

    private readonly RequestDelegate _next;
    private readonly ILogger<SecurityHeadersMiddleware> _logger;
    private readonly bool _hstsAllowed;
    private readonly (string Name, string Value)[] _headers;

    public SecurityHeadersMiddleware(
        RequestDelegate next,
        IOptions<SecurityHeaderOptions> options,
        IHostEnvironment environment,
        ILogger<SecurityHeadersMiddleware> logger
    )
    {
        _next = next;
        _logger = logger;
        _hstsAllowed = !environment.IsDevelopment();
        _headers =
        [
            ("Content-Security-Policy", BuildPolicy(options.Value)),
            ("X-Content-Type-Options", "nosniff"),
            ("Referrer-Policy", "strict-origin-when-cross-origin"),
        ];
    }

    public Task InvokeAsync(HttpContext context)
    {
        // Before the next middleware: a later component (the admin) reads the mark while it prepares its own response.
        context.Items[ForgeCmsHttpContextItems.SecurityHeadersApplied] = true;
        context.Response.OnStarting(ApplyAsync, context);
        return _next(context);
    }

    private Task ApplyAsync(object state)
    {
        var context = (HttpContext)state;
        var headers = context.Response.Headers;
        foreach (var (name, value) in _headers)
        {
            Set(headers, name, value);
        }

        if (_hstsAllowed && context.Request.IsHttps)
        {
            Set(headers, "Strict-Transport-Security", Hsts);
        }

        return Task.CompletedTask;
    }

    private void Set(IHeaderDictionary headers, string name, string value)
    {
        if (headers.ContainsKey(name))
        {
            LogExistingHeader(_logger, name);
            return;
        }

        headers[name] = value;
    }

    private string BuildPolicy(SecurityHeaderOptions o)
    {
        var builder = new StringBuilder();
        Directive(builder, "default-src", ["'self'"], o.DefaultSources);
        Directive(builder, "script-src", ["'self'"], o.ScriptSources);
        Directive(builder, "style-src", ["'self'"], o.StyleSources);
        Directive(builder, "img-src", ["'self'", "data:"], o.ImageSources);
        Optional(builder, "font-src", o.FontSources);
        Optional(builder, "connect-src", o.ConnectSources);
        Optional(builder, "media-src", o.MediaSources);
        Optional(builder, "frame-src", o.FrameSources);
        _ = builder.Append("object-src 'none'; base-uri 'self'; ");
        Directive(builder, "form-action", ["'self'"], o.FormActionSources);
        _ = builder.Append("frame-ancestors 'none'");
        return builder.ToString();
    }

    private void Optional(StringBuilder builder, string name, IList<string> added)
    {
        if (added.Count > 0)
        {
            Directive(builder, name, ["'self'"], added);
        }
    }

    private void Directive(StringBuilder builder, string name, string[] fixedSources, IList<string> added)
    {
        _ = builder.Append(name);
        foreach (var source in fixedSources)
        {
            _ = builder.Append(' ').Append(source);
        }

        foreach (var source in added)
        {
            if (IsValid(source))
            {
                _ = builder.Append(' ').Append(source);
            }
            else
            {
                LogInvalidSource(_logger, name, LogText.Clean(source));
            }
        }

        _ = builder.Append("; ");
    }

    private static bool IsValid(string? source) =>
        !string.IsNullOrEmpty(source)
        && !source.Any(static c => char.IsControl(c) || char.IsWhiteSpace(c) || c is ';' or ',');

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Ignored invalid source '{Source}' of the Content-Security-Policy directive {Directive}: a source must not be empty or contain white space, control characters, ';' or ','."
    )]
    private static partial void LogInvalidSource(ILogger logger, string directive, string source);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The response already has the header {Header}; the security headers keep it."
    )]
    private static partial void LogExistingHeader(ILogger logger, string header);
}
