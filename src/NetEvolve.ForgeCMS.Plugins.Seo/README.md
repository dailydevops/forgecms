# NetEvolve.ForgeCMS.Plugins.Seo

Search engine metadata for pages and posts: description, Open Graph, Twitter card, `noindex`, feed discovery links, JSON-LD and the `robots.txt` rules.

```csharp
builder.Services.AddForgeCms().AddSeo(o =>
{
    o.DefaultImage = "/img/share.png";
    o.RobotsDisallow.Add("/drafts/");
});
```

## Options (`SeoOptions`)

| Option | Default | Meaning |
| --- | --- | --- |
| `OpenGraph` | `true` | `og:*`, `article:*` and `twitter:card` tags. |
| `JsonLd` | `true` | `application/ld+json` blocks. |
| `FeedLinks` | `true` | `<link rel="alternate">` for `Head.Feeds`. |
| `Robots` | `true` | The `robots.txt` rules only; the `noindex` meta tag is always written. |
| `DefaultImage` | empty | Image for pages without one: absolute `http`/`https` or site-relative (`/img/a.png`, no query, fragment or dot segment). |
| `DescriptionMaxLength` | 160 | 50 to 300; `og:description` is shortened at a word boundary and ends in `…`. `<meta name="description">` is not shortened. |
| `RobotsDisallow` | empty | At most 20 extra `Disallow` paths for every crawler; the core checks them. |

The options are host code and read at start; there is no site settings section, so the admin does not offer them. A stored `seo` section has no effect.

A value out of range (or a `null` path) makes `AddSeo` throw, so the host does not start. An unusable `DefaultImage` does not: it is reported once as `SeoImageInvalid` and left out.

## Data flow

1. The core fills `HeadModel` while it builds the page (`Title`, `Kind`, `Url`, `CanonicalUrl`, `Image`, dates, authors, breadcrumbs, feeds, alternates, `IsDraft`). The plugin reads nothing else.
2. The head contribution `SeoHead` renders from that model through the core's head renderer. Every value is HTML-encoded by Razor; JSON-LD is built with `System.Text.Json` and its default encoder (`<`, `>`, `&`, quotes and non-ASCII become `\uXXXX`), so no value can end the script element.
3. The image is the page image, else `DefaultImage`. One that is not a usable address is left out and reported as `SeoImageInvalid` through the diagnostics sink (owner `plugin.seo`, at most 100 entries).
4. The plugin hands `User-agent: *` / `Disallow: /search` (plus `RobotsDisallow`) to the core with `AddRobotsGroup`; the core validates, merges and serves `/robots.txt`.

`canonical` and `hreflang` links are written by the theme and not repeated here. There is no `SearchAction` and no `Organization` in the JSON-LD. A page of kind `Search` or `NotFound`, and a draft preview, get `<meta name="robots" content="noindex">`.
