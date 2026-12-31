namespace NetEvolve.ForgeCMS.Translation.DeepL;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>Translates through the DeepL REST API v2 (<c>POST /v2/translate</c>).</summary>
internal sealed partial class DeepLTranslationProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<DeepLOptions> options,
    ILogger<DeepLTranslationProvider> logger
) : ITranslationProvider
{
    // Documented limits: 50 texts and 128 KiB of request body per request; the byte budget stays well below the body limit for escaping.
    internal const int MaxTextsPerRequest = 50;
    internal const int MaxBytesPerRequest = 64 * 1024;

    private readonly DeepLOptions _options = options.Value;

    public string Name => "DeepL";

    public async ValueTask<TranslationResult> TranslateAsync(
        IReadOnlyList<string> segments,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(segments);
        ct.ThrowIfCancellationRequested();
        if (segments.Count == 0)
        {
            return TranslationResult.Success([]);
        }

        if (
            !DeepLLanguages.TryMapSource(sourceLanguage, out var source)
            || !DeepLLanguages.TryMapTarget(targetLanguage, out var target)
        )
        {
            return Fail("A language tag is not valid.");
        }

        var client = httpClientFactory.CreateClient(DeepLOptions.HttpClientName);
        var translated = new List<string>(segments.Count);
        foreach (var batch in Batches(segments))
        {
            var (texts, failure) = await TranslateBatchAsync(client, batch, source, target, ct).ConfigureAwait(false);
            if (failure is not null)
            {
                return Fail(failure);
            }

            translated.AddRange(texts!);
        }

        return TranslationResult.Success(translated);
    }

    private static IEnumerable<List<string>> Batches(IReadOnlyList<string> segments)
    {
        var batch = new List<string>();
        var bytes = 0;
        foreach (var segment in segments)
        {
            var size = Encoding.UTF8.GetByteCount(segment);
            if (batch.Count > 0 && (batch.Count == MaxTextsPerRequest || bytes + size > MaxBytesPerRequest))
            {
                yield return batch;
                batch = [];
                bytes = 0;
            }

            batch.Add(segment);
            bytes += size;
        }

        yield return batch;
    }

    private async Task<(List<string>? Texts, string? Failure)> TranslateBatchAsync(
        HttpClient client,
        List<string> batch,
        string source,
        string target,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_options.BaseUrl, "/v2/translate"))
            {
                Content = JsonContent.Create(new Request(batch, source, target)),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("DeepL-Auth-Key", _options.ApiKey);
            using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (
                    null,
                    response.StatusCode == HttpStatusCode.TooManyRequests
                        ? "DeepL rate limit exceeded (HTTP 429)."
                        : $"DeepL returned HTTP {(int)response.StatusCode}."
                );
            }

            var body = await response.Content.ReadFromJsonAsync<Response>(ct).ConfigureAwait(false);
            return body?.Translations is { } translations && translations.All(t => t?.Text is not null)
                ? translations.Count == batch.Count
                    ? ([.. translations.Select(t => t.Text!)], null)
                    : (null, "DeepL returned a different number of translations than requested.")
                : (null, "DeepL returned a malformed response.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "DeepL request timed out.");
        }
        catch (HttpRequestException)
        {
            return (null, "DeepL could not be reached.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, "DeepL returned a malformed response.");
        }
    }

    private TranslationResult Fail(string reason)
    {
        LogFailure(logger, reason);
        return TranslationResult.Failure(reason);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Translation with DeepL failed: {Reason}")]
    private static partial void LogFailure(ILogger logger, string reason);

    private sealed record Request(
        [property: JsonPropertyName("text")] IReadOnlyList<string> Text,
        [property: JsonPropertyName("source_lang")] string SourceLang,
        [property: JsonPropertyName("target_lang")] string TargetLang
    )
    {
        [JsonPropertyName("preserve_formatting")]
        public bool PreserveFormatting { get; init; } = true;
    }

    private sealed record Response([property: JsonPropertyName("translations")] List<Item>? Translations);

    private sealed record Item([property: JsonPropertyName("text")] string? Text);
}
