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

### Optional slots

The twelve slots above are required. The slots below are marked `[OptionalSlot]`: a theme may leave them out, the start does not fail, and `ForgeTemplate` renders nothing for a marked slot that has no component. A theme or `ReplaceTemplate` can still register a component for any of them. Components that the core ships as defaults are written by the feature that owns the slot (see [Tags and categories](#tags-and-categories)).

| Slot | Model | What it renders |
| --- | --- | --- |
| `Head` | `HeadModel` (`CanonicalUrl`, `Description`, `Alternates`, `Feeds`, `Breadcrumbs`, `Published`, `Authors`) | Additions to the document head. The data is `SiteLayoutModel.Head`; the `hreflang` alternates are `Head.Alternates`. |
| `Comments` | `CommentsModel` (`PageUrl`, `Title`, `Language`) | The place for comments below a post. A plugin provides the component; without one there are no comments. |
| `ConsentPlaceholder` | `ConsentPlaceholderModel` | A placeholder for an embed from a third party; nothing is requested before the click. |
| `FeedTemplate` | `FeedModel` (`Format` is `Atom` or `Rss`) | An Atom or RSS feed. Entries carry a summary only. The core default writes `/feed.xml` and `/rss.xml`, see [Documents](documents.md#feeds-and-sitemap). |
| `SitemapTemplate` | `SitemapModel` | The XML sitemap. The core default writes `/sitemap.xml`, see [Documents](documents.md#feeds-and-sitemap). |
| `TermOverview` | `TermOverviewModel` (`Title`, `Kind`, `Terms`) | The overview of all tags or categories. Term pages themselves use `PostList`. |
| `AuthorPage` | `AuthorPageModel` (`Author`, `Posts`) | The page of one author. |
| `AuthorBox` | `AuthorBoxModel` (`Authors`) | The authors of a post. |
| `PageToc` | `PageTocModel` (`Entries` of `Id`, `Text`, `Level`) | The table of contents. `PageModel.Toc` and `PostModel.Aids.Toc` carry it. |
| `ReadingTime` | `ReadingTimeModel` (`Minutes`, `WordCount`) | The reading time. |
| `RelatedPosts` | `RelatedPostsModel` (`Posts`) | Related posts. |
| `SeriesNavigation` | `SeriesNavigationModel` (`Name`, `Entries`) | The other posts of a series. |
| `PostNavigation` | `PostNavigationModel` (`Previous`, `Next`) | The previous and next post. |
| `LanguageSwitcher` | `LanguageSwitcherModel` (`Languages`) | Links to other languages of the page. |
| `SearchForm` | `SearchFormModel` (`Action`, `Query`, `ParameterName`) | A GET form to the search page. `SiteLayoutModel.Search` carries the model, `null` when the search is off, has no `SearchResults` component or is hidden by content, and in the static export. See [search](search.md). |
| `SearchResults` | `SearchResultsModel` (`Query`, `Error`, `State`, `Results`, `TotalCount`, `Page`, `PageCount`, `PreviousPageUrl`, `NextPageUrl`) | The search page: heading, state, hits with snippets and paging. It renders no form; the one form is the `SearchForm` slot, which the layout places after the header. Every string is plain text. See [search](search.md). |

## Tags and categories

A term page (`/tags/dotnet/`) is rendered with the `PostList` slot and a `PostListModel` (title is the display name of the term, the posts are the term's items, the previous and next addresses are `/tags/dotnet/page/2/` and the term page itself). The overviews (`/tags/`, `/categories/`) use the optional `TermOverview` slot with a `TermOverviewModel` (`Title` is `Tags` or `Categories`, `Terms` are `TermItem` entries with name, relative address and item count, by name).

The core ships a default component for `TermOverview`: a heading and a list of links with the count. It is registered only when neither the theme nor the host registered a component for the slot (the last registration wins as for every slot, and the check runs after all registrations, so the order of the calls does not matter). Until the plugin API registers defaults itself, this is the only slot the core fills this way. The default writes every name and address as encoded text. Names come from front matter and are untrusted: render `TermItem.Name` as text and `TermItem.Url` as an attribute value, never as markup.

`PostModel.Tags` and `PostModel.Categories` hold the terms of a post that have a page, with their address and count; a term that was rejected or has no page is not in the list.

`PostModel` also carries `Url` (site-relative address, `null` when unknown), `Tags` and `Categories` (`TermItem` lists), `Authors` (`AuthorProfile` list; a theme renders `new AuthorBoxModel(Model.Authors)`) and `Comments` (`CommentsModel`, `null` when comments are off); the lists default to empty. `SiteLayoutModel.LanguageSwitcher` is the model of the `LanguageSwitcher` slot, `null` when the site has one language.

## Authors

A post that names authors (`authors: [jane-doe]`) gets `PostModel.Authors`: the profiles that exist and are public, each with its address (`/authors/jane-doe/`). A layout renders them with the `AuthorBox` slot (`new AuthorBoxModel(Model.Authors)`). The page `/authors/<id>/` uses the optional `AuthorPage` slot with an `AuthorPageModel` (`Author`, and `Posts`, a `PostListModel` that a component renders with `PostList`). The overview `/authors/` is rendered by a default core component (heading and a list of links with the count); it has no slot. `AuthorProfile.Bio` is plain text and every text is encoded by the component; a component must emit a link only for `http` and `https` addresses and set `rel="nofollow noopener noreferrer"` on it (the loader already drops other schemes). The default theme registers components for `AuthorBox` and `AuthorPage`; its post layout renders the box only when the post has authors.

`PostModel.Aids` (`ReadingAidsModel`) bundles the reading aids of a post; a member is `null` when the aid does not apply. The default theme renders the five reading aids (see [Reading aids in the default theme](#reading-aids-in-the-default-theme)). Its `LanguageSwitcher` renders the links when the page has at least two languages (see [Serving languages](content.md#serving-languages)), and its layout writes the canonical and `hreflang` alternate links from `SiteLayoutModel.Head`. It registers none for `Comments` or for the slots the core provides defaults for.

The models validate their input when they are created, also through `with`:

- `AuthorLink.Url` is absolute with the scheme `http`, `https` or `mailto`. `AuthorProfile.Avatar` is a site-relative address (one leading `/`, no `//`, no backslash, no control character). `AuthorProfile.Bio` is plain text; render it encoded.
- `TocEntry.Level` is 1 to 6, `ReadingTimeModel.Minutes` at least 1.
- `FeedModel`, `FeedEntry` and `SitemapEntry` addresses are absolute `http` or `https`. Text in `FeedModel` and `FeedEntry` has characters that are invalid in XML 1.0 removed (control characters except tab, line feed and carriage return, U+FFFE, U+FFFF, unpaired surrogates).

#### Consent placeholder contract

A third-party embed (for example a comment widget) must not contact its provider before the visitor agrees, and the Content Security Policy allows only scripts of the site. A plugin therefore supplies its own loader script on the site's origin and describes the embed with `ConsentPlaceholderModel`:

- `ProviderId` matches `^[a-z0-9][a-z0-9-]{0,31}$`; `ProviderName` is the visible name.
- `LoaderUrl` is the site-relative address of the loader: one leading `/`, no `//`, no backslash, no control character.
- `Settings` become `data-*` attributes. Names match `^data-[a-z0-9-]{1,48}$`; at most 16 settings, each value at most 256 characters. The component renders them as attributes of the placeholder element and renders `LoaderUrl` as `data-loader`.
- `PrivacyPolicyUrl` is the only address that may point to a third party (absolute `http` or `https`); the placeholder HTML contains no other third-party address.

Which layout slot a page uses: the `slot` of its front matter, otherwise the `defaultSlot` of its collection. Only `PageLayout` and `PostLayout` are accepted there.

`Content`, `Intro` and similar members are `RenderFragment`s that hold the rendered Markdown. Everything else (titles, summaries, addresses) comes from content and must be rendered as encoded text; Razor does that by default. The `Url` values of `NavigationItem` and `PostCardModel` are site-relative addresses built by the core.

To render a nested slot inside a component, use `ForgeTemplate`:

```razor
<ForgeTemplate Slot="typeof(PostCard)" Model="post" />
```

## Reading aids

The core fills the models of the five reading aids (rules and limits: [Content](content.md#reading-aids)): `PageModel.Toc` for a page, `PostModel.Aids` for a post, with `Toc`, `ReadingTime`, `RelatedPosts`, `Series` and `Navigation`. A member is `null` when the aid does not apply, so a layout writes an aid only when its model is there:

```csharp
if (Model.Aids.Toc is { } toc)
{
    builder.OpenComponent<ForgeTemplate>(0);
    builder.AddAttribute(1, nameof(ForgeTemplate.Slot), typeof(PageToc));
    builder.AddAttribute(2, nameof(ForgeTemplate.Model), toc);
    builder.CloseComponent();
}
```

Every aid is its own slot and is replaced on its own (`ReplaceTemplate<ReadingTime, MyReadingTime>()`); the others keep their components. `TocEntry.Text`, titles and the series name are plain text and must be encoded by the component (the default Razor syntax does that). All addresses are site-relative and point to publicly listed content only.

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

- The last registration for a slot wins. Four layers apply in a fixed order, the later layer winning: core defaults, the theme, the [plugins](plugins.md) (sorted by name), then the host (`ReplaceTemplate`). `ReplaceTemplate` therefore wins over a plugin and over the theme whatever the order of the calls.
- The component file needs `@using NetEvolve.ForgeCMS.Abstractions.Templates` (for example in `_Imports.razor`).

## Themes

A theme is a class that implements `IForgeTheme` and registers one component per slot in `Configure`. It also states the color modes it supports.

- `AddForgeCmsTheme<TTheme>()` needs a public parameterless constructor (`new()`).
- Exactly one theme must be registered. The start fails for none (`There is no theme registered; call AddForgeCmsTheme<TTheme>().`) and for more than one.
- The start also fails when a slot defined by ForgeCMS has no component (`No component is registered for the slots: ...`). A theme must cover all twelve required slots above; the [optional slots](#optional-slots) may be left out. The start fails likewise for a registered directive whose slot has no component, see [Directives](directives.md#your-own-directive). Themes and plugins compile against `NetEvolve.ForgeCMS.Abstractions` only.
- To let [plugins](plugins.md#head-contributions) add to the page head, a theme places `<HeadContributions Model="Model.Head" />` inside its `<head>` (`@using NetEvolve.ForgeCMS.Abstractions.Plugins`). A theme without it shows no head contribution of any plugin. The default theme has it.
- Static files of a theme (a Razor class library) are served below `/_content/<assembly name>/` through `MapStaticAssets()`, with fingerprinted addresses.

### The default theme

`NetEvolve.ForgeCMS.Theme.Default` provides `DefaultTheme` (namespace `NetEvolve.ForgeCMS.Theme.Standard`; the namespace avoids the reserved word `Default`).

- Plain CSS with light and dark mode. The mode follows `prefers-color-scheme` until the visitor uses the toggle; the choice is kept in the browser's `localStorage` under the key `forgecms-theme` (`light` or `dark`). A script in the head applies it before the first paint.
- No external URLs: stylesheet, scripts and the syntax highlighter (highlight.js 11.13.0, "common" build) are served from the site itself. The highlighter is loaded only on pages that contain a `pre code` element.
- Skip link, landmarks and a visible preview notice for drafts.
- Component classes carry the prefix `forge-` (`forge-article`, `forge-card`, `forge-note`).

### Reading aids in the default theme

The default theme fills the five reading-aid slots; each aid renders only when its model is there and nothing at all when its list is empty. The texts are fixed English, like the rest of the theme.

| Slot | Markup |
|---|---|
| `ReadingTime` | A paragraph with plain text, for example `5 min read`. |
| `SeriesNavigation` | `nav` named "Series": the series name and an ordered list; the current entry is a `span` with `aria-current="page"`, the others are links. |
| `PageToc` | `nav` named "Table of contents": the flat entries are nested by `Level` in lists; entries without an id or text are left out. |
| `PostNavigation` | `nav` named "Previous and next posts": the previous and next link with `rel="prev"` and `rel="next"`; one side alone is fine. |
| `RelatedPosts` | A `section` named "Related posts" with a heading and a list of links (title, date when known). |

`DefaultPostLayout` writes them in this order: title, date, reading time, series, table of contents, content, authors, previous/next, related posts. `DefaultPageLayout` writes the table of contents after the title. Addresses that are not a site path or an http/https address are shown as plain text; all values are encoded; the styles are in `theme.css` (variables of the theme only), there is no script and no inline style. Replace one aid with `ReplaceTemplate<ReadingTime, MyReadingTime>()`; the other four keep the default.
