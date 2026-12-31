# NetEvolve.ForgeCMS.Translation.Azure

Translation provider for ForgeCMS that calls the [Azure Translator v3 REST API](https://learn.microsoft.com/azure/ai-services/translator/text-translation/reference/v3/translate) (`POST /translate?api-version=3.0`). It depends on the ForgeCMS Abstractions only.

```csharp
builder.Services.AddForgeCms()
    .AddFlatFileStore()
    .AddAzureTranslation();
```

```json
{ "ForgeCms": { "Translation": { "Azure": { "ApiKey": "<from your secret store>", "Region": "westeurope" } } } }
```

| Key (`ForgeCms:Translation:Azure:`) | Default | Meaning |
| --- | --- | --- |
| `ApiKey` | none, required | Sent as `Ocp-Apim-Subscription-Key`. Read from configuration only; never logged and never part of a failure reason. |
| `Region` | none | Sent as `Ocp-Apim-Subscription-Region`; required for regional and multi-service resources. |
| `Endpoint` | `https://api.cognitive.microsofttranslator.com` | Must be an absolute `https` address. |
| `Timeout` | 30 s | Time one request may take. |

The options are validated when the host starts. The provider uses the named `HttpClient` `AzureTranslatorOptions.HttpClientName`. No retry is built in.

- **Batching.** At most 1000 texts and 50,000 characters per request (the documented limits); larger inputs are split, the order is kept.
- **Languages.** The primary subtag is sent (`de-DE` is `de`, `pt-BR` is `pt`); `pt-PT` is `pt-pt`, `fr-CA` is `fr-ca`, Chinese is `zh-Hans` or `zh-Hant`. Text is sent as `textType=plain`.
- **Failures** are `TranslationResult.Failure` with reasons without secrets or response bodies: HTTP error, HTTP 429, timeout, unreachable service, malformed response, wrong number of translations. Cancellation throws.
