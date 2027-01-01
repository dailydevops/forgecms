# ForgeCMS

[![License](https://img.shields.io/github/license/dailydevops/forgecms.svg)](LICENSE)
[![Build Status](https://img.shields.io/github/actions/workflow/status/dailydevops/forgecms/cicd.yml?branch=main)](https://github.com/dailydevops/forgecms/actions)

File-based, Markdown-first content management system for ASP.NET Core, built from Razor Components (.NET 11).

## What Milestone 1 ships

- **Content as files.** Pages and posts are Markdown files with YAML front matter below a content root. A `forgecms.yaml` file defines the site and its collections. Changes to files are picked up while the application runs. See [Site configuration](docs/site-configuration.md) and [Content](docs/content.md).
- **Page lookup and permalinks.** The address of a page follows its file path or is set with a `permalink`. Overviews are generated and paged. Conflicts never crash the site; they are skipped and reported. Old addresses listed in `aliases` answer `301` to the page; the static export writes a meta refresh page for each. See [Content](docs/content.md).
- **Razor Component templates.** Every part of a page is a slot that a theme fills and that you can replace with your own component. Markdown directives (`:::note{kind="tip"}`) render through the same slots. A default theme with light and dark mode is included. See [Templates](docs/templates.md) and [Directives](docs/directives.md).
- **Administration UI.** List, create, edit and delete content, check a draft before saving, and read the content diagnostics. The admin needs an authentication scheme and a policy from the host. See [Admin](docs/admin.md).
- **Drafts and preview.** Drafts answer "not found" to everyone, except to requests your host allows to preview them.
- **Security defaults.** A strict Content Security Policy and further security headers, compression that skips sensitive responses, safe asset delivery, and no third-party requests. See [Security](docs/security.md) and [Data flow](docs/data-flow.md).
- **Static export.** Write the published site as static files. See [Static export](docs/static-export.md).
- **Diagnostics.** Broken files, conflicts and broken links are collected and listed with a stable code. See [Diagnostics](docs/diagnostics.md).

## Quick start: clone the repository and run the sample

The packages are not published yet. The quick start therefore runs the sample site that lives in this repository.

You need [Git](https://git-scm.com/) and the .NET SDK required by [`global.json`](global.json) (11.0.101 or a later feature band of .NET 11).

```bash
git clone https://github.com/dailydevops/forgecms.git
cd forgecms
dotnet run --project samples/ForgeCMS.Sample -- --urls http://localhost:5080 --environment Development
```

The first run restores packages and builds the sample. When the console shows `Now listening on: http://localhost:5080`, open the address in a browser.

What you get:

| Address | What it is |
| --- | --- |
| <http://localhost:5080/> | The start page of the sample content |
| <http://localhost:5080/about> | A single-file page |
| <http://localhost:5080/docs/> | A section overview with a nested page, `/docs/getting-started/`, that has a page-local image |
| <http://localhost:5080/posts/> | The post overview, with one post below `/posts/hello-forgecms` |
| <http://localhost:5080/cms> | The admin UI |

The sample content lives in [`samples/ForgeCMS.Sample/content`](samples/ForgeCMS.Sample/content). Edit or add a Markdown file there while the sample runs and reload the page to see the change; in `Development` the browser also reloads by itself.

> [!WARNING]
> `--environment Development` switches on the sample's development sign-in. It signs **every** request in as one fixed user with the admin role, so the admin and all drafts are open to everyone who can reach the port. It exists only to try the sample on your own machine. It is not an authentication scheme and must never be used on a server that other people can reach. See [Security](docs/security.md).

Without `--environment Development` the sample runs with a placeholder authentication scheme that nobody can sign in to: drafts and the admin answer 401 or 404. Static files of the default theme are then not served by `dotnet run` (the stylesheet answers 404), so this mode is not useful for trying the sample.

Stop the sample with `Ctrl+C`.

To write the sample as static files instead, run `dotnet run --project samples/ForgeCMS.Sample -- --export <directory> [--overwrite]`. The sample exports and ends without listening on a port; see [Static export](docs/static-export.md#run-the-export-from-the-sample).

## Use it in your own application

> [!NOTE]
> This section applies once the first packages are published. Until then, reference the projects in `src/` from your own solution, as the sample does.

A host is an ASP.NET Core web application that registers the packages and maps the ForgeCMS page endpoint. The smallest host serves a content root (a folder with `forgecms.yaml`) with the default theme:

```csharp
var builder = WebApplication.CreateBuilder(args);

// The audit log is mandatory and needs a directory outside the project directory, the content root and wwwroot.
// The temporary directory lets the example start; use a persistent directory for a real site.
builder
    .Services.AddForgeCms(o => o.Audit.DataDirectory = Path.Combine(Path.GetTempPath(), "mysite-audit"))
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>();

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();
app.UseRouting();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapForgeCms();
app.Run();
```

The content root is read from the configuration key `ForgeCms:ContentRoot` (environment variable `ForgeCms__ContentRoot`) and defaults to `content` below the application content root. The folder must contain a `forgecms.yaml`; see [Site configuration](docs/site-configuration.md).

To add the admin, register an authentication scheme and a policy. The admin refuses to start without a policy:

```csharp
var builder = WebApplication.CreateBuilder(args);

// The audit log is mandatory and needs a directory outside the project directory, the content root and wwwroot.
// The temporary directory lets the example start; use a persistent directory for a real site.
builder
    .Services.AddForgeCms(o => o.Audit.DataDirectory = Path.Combine(Path.GetTempPath(), "mysite-audit"))
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>();

// Your own authentication scheme goes here; the cookie scheme below only shows where it is registered.
builder.Services.AddAuthentication("Cookies").AddCookie();
builder.Services.AddAuthorization();
builder.Services.AddForgeCmsAdmin(o =>
{
    o.RequirePolicy(p => p.RequireAuthenticatedUser().RequireClaim("role", "cms-admin"));
    o.MapRoles("role", "cms-admin", AdminRole.Admin);
});

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();
app.MapForgeCmsAdmin("/cms");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapForgeCms();
app.Run();
```

Keep `UseForgeCmsSecurityHeaders()` in every host that maps the admin: it gives the admin responses the full Content Security Policy (see [Admin](docs/admin.md#response-headers-of-the-admin-pages)). Replace the placeholder cookie scheme with a real sign-in before any editor uses the host. The sample's development sign-in is not a template for production; see [Security](docs/security.md).

Both host examples were compiled against the current code; see [Host API and options](docs/host-api.md) for every option, the order of the middleware and the other registration methods.

## Documentation

- [Site configuration](docs/site-configuration.md): every key of `forgecms.yaml`
- [Content](docs/content.md): page lookup rules, front matter, permalinks, paging, assets
- [Directives](docs/directives.md): `:::note` and your own directives
- [Templates](docs/templates.md): slots, replacing a template, themes
- [Host API and options](docs/host-api.md): registration, options, middleware
- [Admin](docs/admin.md): what the admin does, authentication and policy
- [Diagnostics](docs/diagnostics.md): codes and where they show up
- [Static export](docs/static-export.md): writing the site as files
- [Data flow](docs/data-flow.md): what is stored and what is sent
- [Security](docs/security.md): guidance for operators

## Packages

- [`NetEvolve.ForgeCMS.Abstractions`](src/NetEvolve.ForgeCMS.Abstractions/README.md): contracts and models shared by all packages
- [`NetEvolve.ForgeCMS`](src/NetEvolve.ForgeCMS/README.md): Markdown pipeline, routing, caching, hot reload, static export
- [`NetEvolve.ForgeCMS.FlatFile`](src/NetEvolve.ForgeCMS.FlatFile/README.md): file-based content and asset store
- [`NetEvolve.ForgeCMS.Theme.Default`](src/NetEvolve.ForgeCMS.Theme.Default/README.md): default theme
- [`NetEvolve.ForgeCMS.Admin`](src/NetEvolve.ForgeCMS.Admin/README.md): administration UI

## Build

```bash
dotnet build ForgeCMS.slnx
dotnet test
```

Contributor and agent conventions are in [AGENTS.md](AGENTS.md); see also [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)

---

> [!NOTE]
> **Made with ❤️ by the NetEvolve Team**
> Visit us at [https://daily-devops.net](https://daily-devops.net) for more information about our services and solutions.
