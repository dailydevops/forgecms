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

Blazor already sets `Content-Security-Policy: frame-ancestors 'self'` on the admin pages. ForgeCMS keeps a header that is already present and logs a warning, so the admin pages carry that header and not the default policy of the public site. Admin pages also send `Cache-Control: no-cache, no-store, max-age=0`.
