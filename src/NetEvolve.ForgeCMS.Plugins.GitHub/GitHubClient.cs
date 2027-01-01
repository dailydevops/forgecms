namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using System.Net.Http.Headers;
using System.Text.Json;

/// <summary>
/// Fetches <c>GET https://api.github.com/repos/{owner}/{name}</c>. One fixed host, no redirects, 10 s timeout,
/// 256 KB response limit. The token goes only into the authorization header of this request.
/// </summary>
internal sealed class GitHubClient(HttpMessageHandler handler, string? token, TimeProvider time)
{
    internal const int MaxResponseBytes = 256 * 1024;
    internal const int MaxLanguageLength = 50;
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private const string BaseAddress = "https://api.github.com/repos/";

    internal static SocketsHttpHandler CreateHandler() => new() { AllowAutoRedirect = false };

    internal async Task<GitHubFetchResult> FetchAsync(string repository, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var http = new HttpClient(handler, disposeHandler: false)
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };
        using var timeout = new CancellationTokenSource(Timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, BaseAddress + repository);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ForgeCMS-GitHub-Plugin", "1"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new(null, $"status{(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                return new(null, "tooLarge");
            }

            var body = await ReadAsync(response, linked.Token).ConfigureAwait(false);
            return body is null ? new(null, "tooLarge") : Parse(body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(null, "timeout");
        }
        // A connection that drops while the body is read throws HttpIOException, an IOException.
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return new(null, "network");
        }
    }

    private static async Task<byte[]?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return buffer.ToArray();
    }

    private static GitHubFetchResult Parse(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (
                root.ValueKind == JsonValueKind.Object
                && Count(root, "stargazers_count") is { } stars
                && Count(root, "forks_count") is { } forks
                && Count(root, "open_issues_count") is { } issues
                && root.TryGetProperty("language", out var language)
                && language.ValueKind is JsonValueKind.String or JsonValueKind.Null
            )
            {
                var text = language.ValueKind == JsonValueKind.String ? Clean(language.GetString()!) : null;
                return new(new GitHubFigures(stars, forks, issues, text), "ok");
            }
        }
        catch (JsonException) { }

        return new(null, "invalid");
    }

    private static long? Count(JsonElement root, string name) =>
        root.TryGetProperty(name, out var e)
        && e.ValueKind == JsonValueKind.Number
        && e.TryGetInt64(out var v)
        && v >= 0
            ? v
            : null;

    private static string? Clean(string value)
    {
        var text = new string([.. value.Where(c => !char.IsControl(c)).Take(MaxLanguageLength)]).Trim();
        return text.Length == 0 ? null : text;
    }
}
