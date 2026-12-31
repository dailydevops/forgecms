namespace NetEvolve.ForgeCMS.Translation.Azure;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>Translates through the Azure Translator v3 REST API (<c>POST /translate?api-version=3.0</c>).</summary>
internal sealed partial class AzureTranslationProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<AzureTranslatorOptions> options,
    ILogger<AzureTranslationProvider> logger
) : ITranslationProvider
{
    // Documented limits of one request: 1000 array elements and 50,000 characters in total.
    internal const int MaxTextsPerRequest = 1000;
    internal const int MaxCharactersPerRequest = 50_000;

    private readonly AzureTranslatorOptions _options = options.Value;

    public string Name => "Azure Translator";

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
            !AzureLanguages.TryMap(sourceLanguage, out var source)
            || !AzureLanguages.TryMap(targetLanguage, out var target)
        )
        {
            return Fail("A language tag is not valid.");
        }

        var client = httpClientFactory.CreateClient(AzureTranslatorOptions.HttpClientName);
        var uri = new Uri(
            _options.Endpoint,
            $"/translate?api-version=3.0&from={Uri.EscapeDataString(source)}&to={Uri.EscapeDataString(target)}&textType=plain"
        );
        var translated = new List<string>(segments.Count);
        foreach (var batch in Batches(segments))
        {
            var (texts, failure) = await TranslateBatchAsync(client, uri, batch, ct).ConfigureAwait(false);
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
        var characters = 0;
        foreach (var segment in segments)
        {
            if (
                batch.Count > 0
                && (batch.Count == MaxTextsPerRequest || characters + segment.Length > MaxCharactersPerRequest)
            )
            {
                yield return batch;
                batch = [];
                characters = 0;
            }

            batch.Add(segment);
            characters += segment.Length;
        }

        yield return batch;
    }

    private async Task<(List<string>? Texts, string? Failure)> TranslateBatchAsync(
        HttpClient client,
        Uri uri,
        List<string> batch,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri)
            {
                Content = JsonContent.Create(batch.Select(t => new Request(t))),
            };
            request.Headers.Add("Ocp-Apim-Subscription-Key", _options.ApiKey);
            if (_options.Region is { Length: > 0 } region)
            {
                request.Headers.Add("Ocp-Apim-Subscription-Region", region);
            }

            using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (
                    null,
                    response.StatusCode == HttpStatusCode.TooManyRequests
                        ? "Azure Translator rate limit exceeded (HTTP 429)."
                        : $"Azure Translator returned HTTP {(int)response.StatusCode}."
                );
            }

            var body = await response.Content.ReadFromJsonAsync<List<Item>>(ct).ConfigureAwait(false);
            return body is not null && body.All(i => i?.Translations is { Count: 1 } t && t[0]?.Text is not null)
                ? body.Count == batch.Count
                    ? ([.. body.Select(i => i.Translations![0].Text!)], null)
                    : (null, "Azure Translator returned a different number of translations than requested.")
                : (null, "Azure Translator returned a malformed response.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "Azure Translator request timed out.");
        }
        catch (HttpRequestException)
        {
            return (null, "Azure Translator could not be reached.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, "Azure Translator returned a malformed response.");
        }
    }

    private TranslationResult Fail(string reason)
    {
        LogFailure(logger, reason);
        return TranslationResult.Failure(reason);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Translation with Azure Translator failed: {Reason}")]
    private static partial void LogFailure(ILogger logger, string reason);

    private sealed record Request([property: JsonPropertyName("Text")] string Text);

    private sealed record Item([property: JsonPropertyName("translations")] List<Translation>? Translations);

    private sealed record Translation([property: JsonPropertyName("text")] string? Text);
}
