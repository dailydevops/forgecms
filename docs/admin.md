# Admin

`NetEvolve.ForgeCMS.Admin` is an interactive Blazor Server application that edits the content of the content store. It is mounted below a path prefix of your choice (`/admin` by default, `/cms` in the sample) and protected by one authorization policy that the host defines.

## What it does

| Screen | Address (below the prefix) | Function |
| --- | --- | --- |
| Dashboard | `/` | Start page with the navigation. |
| Content | `/content` | The collections of the site. |
| Collection list | `/content/<collection>` | Items with title, path and status. Filter by title or path, show drafts only, page through the list, publish or unpublish an item, open it for editing, or create a new item. |
| New item | `/content/<collection>/new` | Title, slug, date (UTC), draft flag, permalink and Markdown body. The file is created as `<collection folder>/<slug>.md`; the slug allows lowercase letters, digits and single hyphens. |
| Edit item | `/content/<collection>/edit/<path>` | The same fields for an existing file. Delete with a confirmation. A preview pane renders the Markdown while you type (in a sandboxed frame). |
| Diagnostics | `/diagnostics` | The current content diagnostics, 50 per page, with a link to the editor of the affected file, see [Diagnostics](diagnostics.md). |

Further behavior:

- **Draft check before saving.** On save the admin checks the draft with the rules the site applies to stored content: the permalink (form and collisions with other items, including the page-local files that would move) and the internal links and asset references in the Markdown. An invalid or colliding permalink is an error and blocks saving. Broken links and asset references, and page-local files that could not follow the permalink (`AssetNotMoved`), are warnings; you can save anyway or go back. If the check cannot run, nothing is saved.
- **Concurrent edits.** Every item has a version. When the file changed since it was opened, a dialog offers to reload or to overwrite.
- **Keeps what it does not edit.** Front matter keys the form does not show (`order`, `summary`, `slot`, your own keys) are written back unchanged. A new item gets a random `id`, which is written to its front matter.
- **No upload screen.** The admin edits Markdown content only. Assets are managed outside the admin.
- The admin texts are English resource files.

## Authentication and policy

ForgeCMS does not sign anyone in. The host registers an authentication scheme and hands the admin a policy:

```csharp
builder.Services.AddForgeCmsAdmin(o =>
    o.RequirePolicy(p => p.RequireAuthenticatedUser().RequireClaim("role", "cms-admin"))
);
```

- There is **no default policy**. Without a call to `RequirePolicy` the start fails with an `OptionsValidationException` ("the admin is fail-closed and has no default policy").
- The policy always requires an authenticated user and must add at least one more requirement (a role, a claim, a custom requirement). A policy that only requires authentication is rejected with an `InvalidOperationException`, so that a public sign-in provider cannot turn "any user" into "an admin".
- The policy applies to every address below the prefix: the screens, the sign-out endpoint, the Blazor hub (`<prefix>/_blazor`) and the framework files below the prefix. Anonymous callers get `401`, signed-in callers without permission `403`. This is also true for an address that no screen matches, so existing and missing admin addresses look the same to them. Only the files in the static web asset manifest stay public, because the shell needs them before the sign-in.
- The sign-out button posts to `<prefix>/sign-out` (antiforgery protected) and signs out of the host's default scheme, then redirects to `/`.
- The admin's policy also decides who may preview drafts on the public site, see [Draft preview](host-api.md#draft-preview-ipreviewauthorizer).

The sample uses a development handler that signs in everybody; read the warning in [Security](security.md#the-samples-development-sign-in).

### Cookies and antiforgery

The admin sets the antiforgery cookie of ASP.NET Core (`.AspNetCore.Antiforgery.*`) on its pages. The authentication cookie, if your scheme uses one, belongs to the host. ASP.NET Core data protection protects the antiforgery token; the key ring and its storage are the host's responsibility.

### Response headers of the admin pages

**Call `UseForgeCmsSecurityHeaders()` in every host that maps the admin.** The admin switches off the `frame-ancestors 'self'` header that Blazor would add to its pages, so the full default policy of [Security](security.md#content-security-policy) applies to the admin responses (pages, `401`, `403`, `404`, framework files), including `frame-ancestors 'none'`. Admin pages also send `Cache-Control: no-cache, no-store, max-age=0`.

Without `UseForgeCmsSecurityHeaders()` the admin sends only `Content-Security-Policy: frame-ancestors 'none'`. That keeps the admin from being framed, but there is no `script-src`, `style-src`, `object-src` or `base-uri` restriction and none of the other headers (`X-Content-Type-Options`, `Referrer-Policy`, `Strict-Transport-Security`). The admin does this only when the response has no `Content-Security-Policy` header yet. A header your host sets is kept as it is.

`ForgeCmsHttpContextItems.SecurityHeadersApplied` (in `NetEvolve.ForgeCMS.Abstractions.Hosting`) is how the admin knows that the middleware is present. The middleware sets it on every request it handles. Do not set it in your host: if you do without the middleware, the admin sends no header at all and the framing protection is gone.

The admin does not use Blazor's default reconnect display, because that one injects an inline style, which `style-src 'self'` blocks. It has its own display, styled by `admin.css`, a stylesheet of the admin package served below the admin prefix (`<prefix>/_content/NetEvolve.ForgeCMS.Admin/admin.css`). The stylesheet is public: like the other files in the static web asset manifest, it is served without sign-in, because the shell needs it before the sign-in. The display shows the state while the connection is lost or being restored. When the server paused the session, or reconnecting failed or was rejected, it offers a link to reload the admin. There is no retry button.
