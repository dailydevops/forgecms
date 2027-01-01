# NetEvolve.ForgeCMS.FlatFile

The file-based content and asset store of ForgeCMS. It reads Markdown files with YAML front matter and a `forgecms.yaml` from a content root, watches the folder for changes, resolves addresses (page lookup, permalinks, overviews, paging) and stores page-local files and `media/` assets.

- Author profiles (the folder `authors/`, one file per author) are indexed with the route index: `/authors/` and `/authors/<id>/` are served from the published posts that name the author in `authors: [id]`; problems produce `InvalidAuthorProfile`, `InvalidAuthor`, `UnknownAuthor`, `InvalidAuthorLink`, `AuthorLimitExceeded` and `AuthorAddressCollision` warnings with the file. Only `http` and `https` links are accepted.
- Tags and categories (`tags`, `categories` in the front matter) are indexed with the route index: the addresses `/tags/`, `/tags/<slug>/` and the same for `categories` are served from the same visible items as the overviews; broken entries produce `InvalidTerm`, `TermSpellingCollision`, `TermLimitExceeded` and `TermAddressCollision` warnings with the file.
- Broken files are skipped with a warning; only an invalid `forgecms.yaml`, or a content root that does not exist, stops the start.
- `FlatFileContentRouteIndex.RefreshAsync` rebuilds the route table at once; the save and delete commands call it before they publish `ContentChanged` (a failed rebuild throws and keeps the old table).
- `publishAt` in the front matter hides a page like a draft until the instant the host names to the route index (`ReEvaluateAsync`; the file watcher passes the current time on every rebuild). An invalid value is reported as `InvalidPublishAt`; see the content documentation.
- `status: review` with `draft: false` publishes the page and is reported as `ReviewStatusContradiction`; `publishing: review:` in `forgecms.yaml` is validated by the configuration loader (`SiteConfiguration.ReviewRequired`). See [Content: Review step](../../docs/content.md#review-step).
- `aliases` in the front matter lists old addresses of a page; the route index answers them with `301` and reports invalid or colliding aliases as warnings (`InvalidAlias`, `AliasCollision`).
- Symbolic links below the content root are ignored; paths cannot leave the root.
- Writes are atomic; the admin saves Markdown files through this store.
- Assets are served with the media type of their extension (an allow-list); SVG and unknown types are downloads.
- Several languages (`site.languages` in `forgecms.yaml`): translations as suffix files (`about.de.md`) or in a language folder above the collection folder (`de/pages/about.md`), both with the same address; the default language has no address prefix. See [Content: Languages](https://github.com/dailydevops/forgecms/blob/main/docs/content.md#languages). A site without the list behaves as before.

## Minimal usage

The content root is a folder with a `forgecms.yaml`:

```yaml
site:
  title: Example Site
  baseUrl: https://example.com

collections:
  - name: pages
    folder: pages
    urlPattern: /{path}
    sort: order
    defaultSlot: PageLayout
```

and Markdown files below the collection folder, for example `pages/index.md`:

```markdown
---
title: Welcome
---
Hello from ForgeCMS.
```

Register the store on the ForgeCMS builder. The content root defaults to `content` below the application content root; set it in code or with the configuration key `ForgeCms:ContentRoot` (environment variable `ForgeCms__ContentRoot`):

```csharp
builder
    .Services.AddForgeCms(o =>
    {
        o.Audit.DataDirectory = "/var/lib/mysite/audit"; // mandatory
        o.DisableHtml = true;
        o.PageCacheDuration = TimeSpan.FromMinutes(10);
        o.ClientCacheMaxAge = TimeSpan.FromMinutes(5);
        o.AssetCacheMaxAge = TimeSpan.FromHours(1);
        o.ReservedPrefixes.Add("/api");
        o.EnableHotReload = false;
    })
    .AddFlatFileStore(o =>
    {
        o.ContentRoot = "/srv/forgecms/content";
        o.WatchForChanges = true;
        o.WatchDebounce = TimeSpan.FromMilliseconds(500);
        o.MaxAssetBytes = 5 * 1024 * 1024;
    })
    .AddForgeCmsTheme<DefaultTheme>();
```

## Documentation

- [Site configuration: every key of forgecms.yaml](https://github.com/dailydevops/forgecms/blob/main/docs/site-configuration.md)
- [Content: page lookup, front matter, permalinks, assets](https://github.com/dailydevops/forgecms/blob/main/docs/content.md)
- [Host API and options](https://github.com/dailydevops/forgecms/blob/main/docs/host-api.md)
- [Diagnostics](https://github.com/dailydevops/forgecms/blob/main/docs/diagnostics.md)
- [Repository README](https://github.com/dailydevops/forgecms/blob/main/README.md)
