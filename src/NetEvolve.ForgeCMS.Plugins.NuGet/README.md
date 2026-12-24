# NetEvolve.ForgeCMS.Plugins.NuGet

Shows the figures of a NuGet package in content: total downloads and the latest stable version.

```csharp
builder.Services
    .AddForgeCms()
    .AddNuGet(["NetEvolve.ForgeCMS", "Another.Package"]);
```

```markdown
::nuget{id="NetEvolve.ForgeCMS"}
```

renders one small line, for example `NetEvolve.ForgeCMS: 1234567 total downloads, latest version 2.1.0`, where the package name is a link to `https://www.nuget.org/packages/<id>`. Digits have no separator, the texts are fixed English and identical in every language. There is no script, no external image and no embedded third-party content.

## Rules

- **The host decides which packages are fetched.** `AddNuGet` takes the list of package ids; an author cannot cause a request. A directive that names a package that is not on the list (or is not a valid id) shows the name as a link without figures (an invalid id shows nothing) and reports the diagnostic `NuGetPackageNotListed` once per name.
- **A package id** has 1 to 100 ASCII letters, digits, `-`, `_` and `.`, starts and ends with a letter or digit and has no `..` (nuget.org limits an id to 100 characters and allows only characters valid in a URL). At most 20 packages. An invalid entry or a longer list makes `AddNuGet` throw `ArgumentException`, so the host does not start.
- **Figures are known only after the first fetch.** Until then, and for a package whose fetch never worked, only the name link is shown. Figures are kept in memory only, shown without a date and stay until the process stops.
- **After a fetch that changed figures** the plugin calls `ISiteCacheInvalidator.InvalidateAllAsync` once, so cached pages show the new numbers (see [Dropping cached pages](../../docs/plugins.md#dropping-cached-pages)). Unchanged figures call nothing.
- **Static export** runs no hosted service: it shows the figures known at that moment, or only the name link, and never fetches.

## Data flow

The plugin sends one `GET` request per listed package to the NuGet search service at `https://azuresearch-usnc.nuget.org/query`, shortly after the start and then every 6 hours. The request contains the package id from the host's list and a fixed user agent (`ForgeCMS-NuGet/1.0`); no cookie, no token, no credentials and no data about visitors or content are sent. A visitor's request never causes a request to NuGet. The plugin adds no origin to the Content Security Policy and loads nothing in the page.

- 10 second timeout; redirects are not followed (a redirect counts as a failure); responses over 256 KB are discarded.
- On failure the fetch is repeated after 1, 5 and 15 minutes, then the 6-hour rhythm resumes. The last known figures stay. A package that still fails after the retries is reported as the diagnostic `NuGetFetchFailed` (see [Diagnostics](../../docs/diagnostics.md#codes-of-plugins)); the entry goes when the fetch works again.
- The plugin declares both codes (`NuGetPackageNotListed`, `NuGetFetchFailed`) with `AddDiagnosticTexts<NuGetDiagnosticResources>`; the English and German texts are in `NuGetDiagnosticResources.resx` and `.de.resx`, so the admin shows them in its language (see [Diagnostic texts of a plugin](../../docs/plugins.md#diagnostic-texts-of-a-plugin)).
- Request and response shape follow the official documentation of the [search service](https://learn.microsoft.com/en-us/nuget/api/search-query-service-resource): `q=packageid:<id>`, `prerelease=false`, response fields `data[].id`, `data[].version`, `data[].totalDownloads` (the sum of `versions[].downloads` when it is missing). The host name is the `SearchQueryService` entry of the nuget.org service index; it is fixed in the code, not configurable.
