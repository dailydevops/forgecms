# ForgeThemeProject

A ForgeCMS theme created with `dotnet new forgecms-theme`. It compiles against `NetEvolve.ForgeCMS.Abstractions` only.

- `SiteTheme` registers one component for each required slot (the `*Component.razor` files), plus the language switcher, the search form, the search results, the author box, page and overview, the term overview, the table of contents, the reading time, related posts, and series and post navigation. The post layout also renders the `Comments` slot, which a comments plugin such as Giscus fills.
- With `consent:` in `forgecms.yaml` the layout shows a consent banner; `wwwroot/consent.js` runs it.
- The static file `wwwroot/theme.css` is served from `/_content/<project name>/theme.css`.
- A host adds the theme with `builder.Services.AddForgeCms().AddForgeCmsTheme<SiteTheme>()`.
