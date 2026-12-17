# Templates and themes

Every part of a rendered page is a **slot**: an abstract component class with a typed model. A **theme** registers one component for each slot. You can replace the component of any slot with your own, without touching the theme.

## Slots

All slots live in `NetEvolve.ForgeCMS.Abstractions.Templates` and derive from `ForgeTemplate<TModel>`.

| Slot | Model | What it renders |
| --- | --- | --- |
| `SiteLayout` | `SiteLayoutModel` | The whole HTML document: page title, language, the content, and the header, sidebar and footer models. `IsPreview` is set for a draft preview; the theme shows the notice. |
| `PageLayout` | `PageModel` (`Title`, `Content`) | The body of a page of a collection whose slot is `PageLayout`. |
| `PostLayout` | `PostModel` (`Title`, `Date`, `Content`) | The body of a page of a collection whose slot is `PostLayout`. |
| `PostList` | `PostListModel` | An overview: title, `Posts` (the cards), `Page`, `PageCount`, `PreviousPageUrl`, `NextPageUrl`, `Intro`. |
| `PostCard` | `PostCardModel` (`Url`, `Title`, `Date`, `Summary`) | One entry of an overview. |
| `Navigation` | `NavigationModel` (`Items` of `Title` and `Url`) | A list of links. |
| `Header` | `HeaderModel` (`SiteTitle`, `Navigation`) | The page header with the navigation of the collections that are `listed` in `header`. |
| `Sidebar` | `SidebarModel` (`Navigation`) | The sidebar (`listed` in `sidebar`). |
| `Footer` | `FooterModel` (`SiteTitle`, `Navigation`) | The page footer (`listed` in `footer`). |
| `NotFound` | `NotFoundModel` (`RequestedPath`) | The body of the `404` page. |
| `ThemeToggle` | `ThemeToggleModel` (`SupportedColorModes`) | The light/dark switch. |
| `NoteDirective` | `NoteModel` (`Kind`, `Content`) | The `note` directive, see [Directives](directives.md). |

Which layout slot a page uses: the `slot` of its front matter, otherwise the `defaultSlot` of its collection. Only `PageLayout` and `PostLayout` are accepted there.

`Content`, `Intro` and similar members are `RenderFragment`s that hold the rendered Markdown. Everything else (titles, summaries, addresses) comes from content and must be rendered as encoded text; Razor does that by default. The `Url` values of `NavigationItem` and `PostCardModel` are site-relative addresses built by the core.

To render a nested slot inside a component, use `ForgeTemplate`:

```razor
<ForgeTemplate Slot="typeof(PostCard)" Model="post" />
```

## Replacing a template

`ReplaceTemplate<TSlot, TComponent>()` renders `TSlot` with `TComponent`. The component **inherits the slot**; it does not derive from `ForgeTemplate<TModel>` directly. That ties it to the model of the slot.

```razor
@inherits PostCard
<article class="my-card">
    <h2><a href="@Model.Url.OriginalString">@Model.Title</a></h2>
    @if (Model.Date is { } date)
    {
        <time datetime="@date.ToString("yyyy-MM-dd")">@date.ToString("yyyy-MM-dd")</time>
    }
    <p>@Model.Summary</p>
</article>
```

```csharp
builder
    .Services.AddForgeCms()
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>()
    .ReplaceTemplate<PostCard, MyPostCard>();
```

- The last registration for a slot wins. The theme's slots are always applied first, so `ReplaceTemplate` wins whatever the order of the calls.
- The component file needs `@using NetEvolve.ForgeCMS.Abstractions.Templates` (for example in `_Imports.razor`).

## Themes

A theme is a class that implements `IForgeTheme` and registers one component per slot in `Configure`. It also states the color modes it supports.

- `AddForgeCmsTheme<TTheme>()` needs a public parameterless constructor (`new()`).
- Exactly one theme must be registered. The start fails for none (`There is no theme registered; call AddForgeCmsTheme<TTheme>().`) and for more than one.
- The start also fails when a slot defined by ForgeCMS has no component (`No component is registered for the slots: ...`). A theme must cover all twelve slots above. The start fails likewise for a registered directive whose slot has no component, see [Directives](directives.md#your-own-directive). Themes and plugins compile against `NetEvolve.ForgeCMS.Abstractions` only.
- Static files of a theme (a Razor class library) are served below `/_content/<assembly name>/` through `MapStaticAssets()`, with fingerprinted addresses.

### The default theme

`NetEvolve.ForgeCMS.Theme.Default` provides `DefaultTheme` (namespace `NetEvolve.ForgeCMS.Theme.Standard`; the namespace avoids the reserved word `Default`).

- Plain CSS with light and dark mode. The mode follows `prefers-color-scheme` until the visitor uses the toggle; the choice is kept in the browser's `localStorage` under the key `forgecms-theme` (`light` or `dark`). A script in the head applies it before the first paint.
- No external URLs: stylesheet, scripts and the syntax highlighter (highlight.js 11.13.0, "common" build) are served from the site itself. The highlighter is loaded only on pages that contain a `pre code` element.
- Skip link, landmarks and a visible preview notice for drafts.
- Component classes carry the prefix `forge-` (`forge-article`, `forge-card`, `forge-note`).
