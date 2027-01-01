namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using System.Net;
using System.Text.Json;

/// <summary>
/// Fetches the figures of one package from the NuGet search service (<c>SearchQueryService</c>, see
/// https://learn.microsoft.com/en-us/nuget/api/search-query-service-resource): a <c>GET</c> to one fixed https host,
/// no redirect, no credentials, a time-out and a size limit. A failure is a result, never an exception; only a
/// cancellation by the caller is thrown.
/// </summary>
internal sealed class NuGetClient(HttpClient http, TimeProvider time)
{
    /// <summary>The fixed host of the search service (the <c>SearchQueryService</c> entry of the nuget.org service index).</summary>
    internal const string Host = "azuresearch-usnc.nuget.org";

    internal const int MaxResponseBytes = 256 * 1024;
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private const int MaxVersionLength = 64;

    /// <summary>Creates the handler of the production client: no redirects, no cookies.</summary>
    internal static SocketsHttpHandler CreateHandler() =>
        new()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = Timeout,
        };

    internal async Task<NuGetFetchResult> FetchAsync(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var timeout = new CancellationTokenSource(Timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://{Host}/query?q=packageid%3A{id}&take=1&prerelease=false&semVerLevel=2.0.0"
            );
            _ = request.Headers.UserAgent.TryParseAdd("ForgeCMS-NuGet/1.0");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return NuGetFetchResult.Failed(
                    "The service did not answer with status 200 (redirects are not followed)."
                );
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                return NuGetFetchResult.Failed("The response is larger than the limit.");
            }

            var stream = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                using var buffer = new MemoryStream();
                var chunk = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(chunk, linked.Token).ConfigureAwait(false)) > 0)
                {
                    await buffer.WriteAsync(chunk.AsMemory(0, read), linked.Token).ConfigureAwait(false);
                    if (buffer.Length > MaxResponseBytes)
                    {
                        return NuGetFetchResult.Failed("The response is larger than the limit.");
                    }
                }

                return Parse(buffer.ToArray(), id);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return NuGetFetchResult.Failed("The request timed out.");
        }
        // A connection that drops while the body is read throws HttpIOException, an IOException.
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return NuGetFetchResult.Failed("The request failed.");
        }
    }

    private static NuGetFetchResult Parse(byte[] json, string id)
    {
        const string Unusable = "The response has an unexpected shape.";
        try
        {
            using var document = JsonDocument.Parse(json);
            foreach (var item in document.RootElement.GetProperty("data").EnumerateArray())
            {
                if (!string.Equals(item.GetProperty("id").GetString(), id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var version = item.GetProperty("version").GetString();
                if (
                    version is not { Length: > 0 and <= MaxVersionLength }
                    || !version.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+')
                )
                {
                    return NuGetFetchResult.Failed(Unusable);
                }

                // totalDownloads is optional in the documentation; it can be inferred from the sum of the versions.
                var downloads = item.TryGetProperty("totalDownloads", out var total)
                    ? total.GetInt64()
                    : item.GetProperty("versions")
                        .EnumerateArray()
                        .Sum(static v => v.GetProperty("downloads").GetInt64());
                return downloads >= 0
                    ? new NuGetFetchResult(new NuGetFigures(downloads, version))
                    : NuGetFetchResult.Failed(Unusable);
            }

            return NuGetFetchResult.Failed("The response does not contain the package.");
        }
        catch (Exception ex)
            when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return NuGetFetchResult.Failed(Unusable);
        }
    }
}
