# NetEvolve.ForgeCMS.Plugins.Comments.Giscus

Comments for posts through [giscus](https://giscus.app), behind a consent placeholder.

```csharp
builder.AddGiscus(o =>
{
    o.Repo = "owner/repository";
    o.RepoId = "R_example";
    o.Category = "Announcements";
    o.CategoryId = "DIC_example";
});
```

The plugin fills the `Comments` slot and the optional `ConsentPlaceholder` slot. A visitor sees a notice, the provider name and a
"Load comments" button. The page requests nothing from giscus before the click; the same-origin loader
(`/_content/NetEvolve.ForgeCMS.Plugins.Comments.Giscus/giscus-loader.js`) then injects the giscus script. The click is the only
condition and nothing is stored. The plugin adds exactly `script-src https://giscus.app` and `frame-src https://giscus.app`.

See [Plugins](../../docs/plugins.md#giscus-comments-plugin) for the options.
