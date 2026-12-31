# NetEvolve.ForgeCMS.Translation.DeepL

Translation provider for ForgeCMS that calls the [DeepL API v2](https://developers.deepl.com/docs/api-reference/translate) (`POST /v2/translate`). It depends on the ForgeCMS Abstractions only.

```csharp
builder.Services.AddForgeCms()
    .AddFlatFileStore()
    .AddDeepLTranslation();
```

```json
{ "ForgeCms": { "Translation": { "DeepL": { "ApiKey": "<from your secret store>" } } } }
```

| Key (`ForgeCms:Translation:DeepL:`) | Default | Meaning |
| --- | --- | --- |
| `ApiKey` | none, required | The DeepL key; sent as `Authorization: DeepL-Auth-Key <key>`. Read from configuration only; never logged and never part of a failure reason. |
| `BaseUrl` | `https://api.deepl.com` | Pro endpoint. Use `https://api-free.deepl.com` for a Free key. Must be an absolute `https` address. |
| `Timeout` | 30 s | Time one request may take. |

The options are validated when the host starts. The provider uses the named `HttpClient` `DeepLOptions.HttpClientName`; configure it through `AddHttpClient` (for example for a proxy or a resilience handler). No retry is built in.

- **Batching.** At most 50 texts and 64 KiB of text per request (DeepL allows 50 texts and 128 KiB); larger inputs are split and the order is kept. One result per segment, or one failure for the whole call.
- **Languages.** The source drops the region (`de-DE` is `DE`). The target keeps it for English and Portuguese (`en-US` is `EN-US`, `pt-BR` is `PT-BR`), maps Chinese to `ZH-HANS` or `ZH-HANT` (`zh-TW`, `zh-HK`, `zh-Hant`) and drops other regions. A tag that is not plain BCP 47 fails the call without a request.
- **Failures** (`TranslationResult.Failure`, reasons without secrets or response bodies): HTTP error, HTTP 429 (rate limit), timeout, unreachable service, malformed response or wrong number of translations. Cancellation throws `OperationCanceledException`.
- Plain text is sent with `preserve_formatting`; the segments never contain code, URLs or template syntax (see `TranslationDocument`).
