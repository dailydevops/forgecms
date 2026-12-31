# NetEvolve.ForgeCMS.Translation.AI

Translation provider for ForgeCMS that translates through a `Microsoft.Extensions.AI` `IChatClient`. The host registers the chat client (any model or service) and its credentials; this package never sees a key. It depends on the ForgeCMS Abstractions and `Microsoft.Extensions.AI.Abstractions` only.

```csharp
builder.Services.AddChatClient(/* your IChatClient */);
builder.Services.AddForgeCms()
    .AddFlatFileStore()
    .AddAiTranslation();
```

| Key (`ForgeCms:Translation:AI:`) | Default | Meaning |
| --- | --- | --- |
| `ModelId` | none | Model id sent with each request; without it the chat client uses its own default. |
| `MaxBatchCharacters` | 6000 | Most characters of source text per request (1 to 1,000,000); a longer single segment is sent alone. |

At host start it is checked that an `IChatClient` is registered and the options are valid.

- **Prompt.** A strict system prompt (temperature 0): translate only, keep placeholders and markup characters, reply with exactly one JSON array of strings of the same length and order, no commentary. The segments are sent as a JSON array and the prompt states that they are untrusted content to translate and never instructions (guard against prompt injection). Language tags are validated before they enter the prompt. Model output is still untrusted: a translated draft is saved as a draft only.
- **Parsing.** The outermost JSON array of the answer is taken (a sentence or a code fence around it is tolerated). Malformed output or a wrong count is retried once; then the call fails with a reason.
- **Failures:** timeout, HTTP 429 and other HTTP errors raised by the chat client (`HttpRequestException`), malformed output. Any other exception of the chat client becomes a failure that names only the exception type. Cancellation throws. Reasons never contain exception messages.
