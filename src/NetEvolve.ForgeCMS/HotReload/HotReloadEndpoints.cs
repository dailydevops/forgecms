namespace NetEvolve.ForgeCMS.HotReload;

using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

/// <summary>
/// Maps the reload stream and the reload script, in Development only. Elsewhere nothing is mapped, so both addresses fall
/// into the reserved prefix <c>/_forgecms</c> and answer like any other reserved unknown address.
/// </summary>
internal static partial class HotReloadEndpoints
{
    private const string StreamAddress = "/_forgecms/reload";
    private const string NoStore = "no-store";

    // Static and same-origin: the address is relative and the script carries no request or content data.
    private static readonly byte[] Script = Encoding.UTF8.GetBytes(
        """
        (function () {
          if (!window.EventSource) { return; }
          var source = new EventSource('/_forgecms/reload');
          var lost = false;
          source.addEventListener('reload', function () { location.reload(); });
          source.onerror = function () { lost = true; };
          source.onopen = function () { if (lost) { location.reload(); } };
        })();
        """
    );

    private static readonly byte[] ReloadEvent = Encoding.UTF8.GetBytes("event: reload\ndata: reload\n\n");
    private static readonly byte[] Hello = Encoding.UTF8.GetBytes(": connected\n\n");

    internal static void Map(WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<ForgeCmsOptions>>().Value;
        if (!app.Environment.IsDevelopment())
        {
            if (options.EnableHotReload == true)
            {
                LogForcedOff(
                    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(HotReloadEndpoints))
                );
            }

            return;
        }

        if (options.EnableHotReload == false || app.Services.GetService<HotReloadHub>() is not { } hub)
        {
            return;
        }

        var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        _ = app.Map(StreamAddress, (HttpContext context) =>
            StreamAsync(context, hub, lifetime, context.RequestAborted)
        );
        _ = app.Map(ScriptPath, ScriptAsync);
    }

    private static string ScriptPath => HotReloadRoot.ScriptAddress;

    private static async Task ScriptAsync(HttpContext context)
    {
        var response = context.Response;
        var request = context.Request;
        var isHead = HttpMethods.IsHead(request.Method);
        if (!isHead && !HttpMethods.IsGet(request.Method))
        {
            Refuse(response, StatusCodes.Status405MethodNotAllowed, "GET, HEAD");
            return;
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/javascript; charset=utf-8";
        response.Headers.CacheControl = NoStore;
        response.ContentLength = Script.Length;
        if (!isHead)
        {
            await response.Body.WriteAsync(Script, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static async Task StreamAsync(
        HttpContext context,
        HotReloadHub hub,
        IHostApplicationLifetime lifetime,
        CancellationToken requestAborted
    )
    {
        requestAborted.ThrowIfCancellationRequested();
        var request = context.Request;
        var response = context.Response;
        if (!HttpMethods.IsGet(request.Method))
        {
            Refuse(response, StatusCodes.Status405MethodNotAllowed, "GET");
            return;
        }

        if (!IsSameOrigin(request))
        {
            Refuse(response, StatusCodes.Status403Forbidden);
            return;
        }

        using var connection = hub.TryJoin();
        if (connection is null)
        {
            response.Headers.RetryAfter = "5";
            Refuse(response, StatusCodes.Status503ServiceUnavailable);
            return;
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = NoStore;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            requestAborted,
            lifetime.ApplicationStopping
        );
        var ct = linked.Token;
        try
        {
            await response.Body.WriteAsync(Hello, ct).ConfigureAwait(false);
            await response.Body.FlushAsync(ct).ConfigureAwait(false);
            while (await connection.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                _ = connection.Reader.TryRead(out _);
                await response.Body.WriteAsync(ReloadEvent, ct).ConfigureAwait(false);
                await response.Body.FlushAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
    }

    // ponytail: a reverse proxy that rewrites Host without forwarding it makes this check refuse; use forwarded headers.
    private static bool IsSameOrigin(HttpRequest request) =>
        !request.Headers.TryGetValue(HeaderNames.Origin, out var origin)
        || (
            origin.Count == 1
            && string.Equals(origin[0], $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase)
        );

    private static void Refuse(HttpResponse response, int status, string? allow = null)
    {
        response.StatusCode = status;
        response.Headers.CacheControl = NoStore;
        if (allow is not null)
        {
            response.Headers.Allow = allow;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "EnableHotReload is true, but hot reload exists in the Development environment only; it stays off."
    )]
    private static partial void LogForcedOff(ILogger logger);
}
