namespace NetEvolve.ForgeCMS.Export;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using NetEvolve.ForgeCMS.Routing;

internal sealed partial class StaticExporter
{
    private const string ThemePrefix = "_content/";

    // A theme legitimately serves these; everything else in a package (LICENSE, .md, .txt, sources) is not a web asset.
    private static readonly HashSet<string> WebAssetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".css",
        ".js",
        ".mjs",
        ".map",
        ".json",
        ".webmanifest",
        ".woff",
        ".woff2",
        ".ttf",
        ".otf",
        ".eot",
        ".png",
        ".jpg",
        ".jpeg",
        ".gif",
        ".webp",
        ".avif",
        ".ico",
        ".svg",
        ".bmp",
    };

    // The endpoints of MapStaticAssets carry a StaticAssetDescriptor. Used fields: Route, Selectors (a content negotiated
    // variant has some), ResponseHeaders (Content-Encoding) and Properties ("label", the plain route of a fingerprinted one).
    private async Task ExportThemeAssetsAsync(IEnumerable<EndpointDataSource> sources, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var endpoint in sources.SelectMany(s => s.Endpoints))
            {
                if (endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is not { } descriptor)
                {
                    continue;
                }

                found = true;
                if (IsVariant(descriptor))
                {
                    continue;
                }

                var label = descriptor.Properties.FirstOrDefault(p => p.Name == "label")?.Value;
                foreach (var route in new[] { descriptor.Route, label })
                {
                    if (route is not null && route.StartsWith(ThemePrefix, StringComparison.Ordinal) && seen.Add(route))
                    {
                        await ExportThemeAssetAsync(endpoint, route, ct).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail("static assets", ex);
            return;
        }

        if (!found)
        {
            Skip("/_content", "the host does not call MapStaticAssets, so theme assets cannot be exported");
        }
    }

    private static bool IsVariant(StaticAssetDescriptor descriptor) =>
        descriptor.Selectors.Count > 0
        || descriptor.ResponseHeaders.Any(h =>
            string.Equals(h.Name, "Content-Encoding", StringComparison.OrdinalIgnoreCase)
        )
        || descriptor.Route.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
        || descriptor.Route.EndsWith(".br", StringComparison.OrdinalIgnoreCase);

    private async Task ExportThemeAssetAsync(Endpoint endpoint, string route, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var address = "/" + route;
        var name = LogText.Clean(address);
        try
        {
            if (address.AsSpan().IndexOfAny("%{}#") >= 0 || OutputPaths.FilePath(_root, address, true) is not { } file)
            {
                Skip(name, "it is not a valid output address");
                return;
            }

            if (!WebAssetExtensions.Contains(Path.GetExtension(file)))
            {
                Skip(name, "it is not a web asset");
                return;
            }

            if (!TryClaim(file))
            {
                Skip(name, "another exported file already uses this path");
                return;
            }

            // In memory, like a request without content negotiation: no Accept-Encoding, no network.
            using var body = new BoundedBuffer(MaxFileBytes);
            var context = new DefaultHttpContext { RequestServices = provider, RequestAborted = ct };
            context.Request.Method = HttpMethods.Get;
            context.Request.Path = address;
            context.Response.Body = body;
            context.SetEndpoint(endpoint);
            if (endpoint.RequestDelegate is not { } invoke)
            {
                Skip(name, "the endpoint cannot be invoked");
                return;
            }

            await invoke(context).ConfigureAwait(false);
            await context.Response.CompleteAsync().ConfigureAwait(false);
            if (
                context.Response.StatusCode != StatusCodes.Status200OK
                || context.Response.Headers.ContentEncoding.Count > 0
            )
            {
                Skip(name, "the site does not answer it with a plain 200 response");
                return;
            }

            _ = body.Seek(0, SeekOrigin.Begin);
            await WriteFileAsync(file, OutputPaths.Segments(address)![..^1], body, ct).ConfigureAwait(false);
            _exported.Add(name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }
}
