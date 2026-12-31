# NetEvolve.ForgeCMS.Plugins.Geo

Generative engine optimization for ForgeCMS: the `/llms.txt` document, a head link to it and the `robots.txt` groups of AI crawlers.

```csharp
builder.Services.AddForgeCms().AddGeo(o =>
{
    o.Description = "Documentation and news of the example project.";
    o.DisallowedCrawlers.Add("CCBot");
});
```

## `/llms.txt`

A `text/plain` document registered with `AddDocument` (see [Documents](../../docs/documents.md#documents-from-plugins)): `# <site title>`, an optional `> <description>`, then one `## <collection>` section per collection with `- [title](absolute address)` lines. Only published items of the default language appear (the route index never lists a draft), collections in the configured order and pages in the order of the index, so the output is deterministic. At most `MaxItems` pages are listed; addresses are built from the configured base address, never from the request. Published content at `/llms.txt` wins over the document, and the static export writes the file like any other document. The output bound of 16 MiB applies; 1000 pages stay far below it.

The component is the replaceable slot `LlmsTemplate` (model `LlmsModel`); replace it with `ReplaceTemplate<LlmsTemplate, MyComponent>()`. Markdown per page is not part of this plugin.

## Options (`GeoOptions`)

| Option | Default | Meaning |
| --- | --- | --- |
| `Description` | empty | One line under the site name, at most 500 characters. |
| `MaxItems` | 200 | 1 to 1000 pages in `/llms.txt`. |
| `HeadLink` | `true` | `<link rel="alternate" type="text/plain" href="…/llms.txt">` in the head of every page except the not-found page. |
| `Robots` | `true` | The `robots.txt` groups below. |
| `DisallowedCrawlers` | empty | At most 20 crawler names that get `Disallow: /`; host code only. |

A value out of range makes `AddGeo` throw, so the host does not start. The options are registered as the typed site settings section `geo` (flat fields only); stored values do not change the running behavior yet, see issue #551.

## `robots.txt`

AI crawlers are allowed by default: `GPTBot`, `ChatGPT-User`, `ClaudeBot`, `PerplexityBot` and `Google-Extended` each get a group with `Allow: /`. A name in `DisallowedCrawlers` (known or not) gets `Disallow: /` instead. The core validates and merges the groups.
