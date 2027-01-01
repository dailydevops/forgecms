# ForgeThemeProject

A ForgeCMS theme created with `dotnet new forgecms-theme`. It compiles against `NetEvolve.ForgeCMS.Abstractions` only.

- `SiteTheme` registers one component for each required slot (the `*Component.razor` files), plus the language switcher, the search form and the search results.
- With `consent:` in `forgecms.yaml` the layout shows a consent banner; `wwwroot/consent.js` runs it.
- The static file `wwwroot/theme.css` is served from `/_content/<project name>/theme.css`.
- A host adds the theme with `builder.Services.AddForgeCms().AddForgeCmsTheme<SiteTheme>()`.
