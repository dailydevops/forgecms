# NetEvolve.ForgeCMS.Theme.Default

The default ForgeCMS theme: components for every slot, plain CSS, light and dark mode, and no request to any other origin. It is a Razor class library; its static files are served below `/_content/NetEvolve.ForgeCMS.Theme.Default/`.

- Light and dark mode follow `prefers-color-scheme` until the visitor uses the toggle. The choice is kept in the browser's `localStorage` under the key `forgecms-theme` and never sent to the server.
- The theme sets no cookie. Stylesheet, scripts and the syntax highlighter (highlight.js, loaded only on pages with a code block) come from the site itself, so the default Content Security Policy of ForgeCMS is enough.
- Consent banner: off unless the `consent:` section of `forgecms.yaml` is set (see the site configuration docs). `consent.js` stores the choice in `localStorage` (`forgecms-consent`), never in a cookie or on the server; hosts read it with `ForgeConsent.status()` or the `forgecms:consent` event on `document`. The banner loads no third-party content.
- The type is `DefaultTheme` in the namespace `NetEvolve.ForgeCMS.Theme.Standard` (the namespace avoids the reserved word `Default`).
- Search: when the site has a search page, the layout renders the `SearchForm` slot directly after the header, and `DefaultSearchResults` renders the result page (heading, state, hits with highlighted snippets, paging). The texts are fixed English, like the rest of the theme.

## Minimal usage

```csharp
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

builder.Services.AddForgeCms().AddFlatFileStore().AddForgeCmsTheme<DefaultTheme>();
```

Call `app.MapStaticAssets()` so the theme's files are served with fingerprinted addresses. Exactly one theme must be registered; replace single components with `ReplaceTemplate<TSlot, TComponent>()`:

```csharp
builder
    .Services.AddForgeCms()
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>()
    .ReplaceTemplate<PostCard, MyPostCard>();
```

## Documentation

- [Templates and themes](https://github.com/dailydevops/forgecms/blob/main/docs/templates.md)
- [Directives](https://github.com/dailydevops/forgecms/blob/main/docs/directives.md)
- [Data flow: cookies and browser storage](https://github.com/dailydevops/forgecms/blob/main/docs/data-flow.md)
- [Repository README](https://github.com/dailydevops/forgecms/blob/main/README.md)
