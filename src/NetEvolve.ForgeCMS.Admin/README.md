# NetEvolve.ForgeCMS.Admin

The administration UI of ForgeCMS, an interactive Blazor Server application mounted below a path prefix of your choice.

- Content: list with filter and drafts-only view, create, edit (title, slug, date, draft flag, permalink, Markdown with a preview), publish and unpublish, publishing workflow (state column and filter, submit, withdraw, approve, reject, schedule; times in UTC), delete, with a version check against concurrent edits.
- A draft check runs before saving: an invalid or colliding permalink blocks the save, broken links and asset references are warnings.
- A diagnostics screen lists the content problems with the code, file and position.
- An assets page lists the assets below `media/`, uploads one file per action (server-built name, counter suffix for a taken name, size limit from `IUploadLimits`) and lets Editor and Admin replace an asset explicitly. Admin can delete an asset after a confirmation dialog that lists the content using it (`IAssetUsage`); unknown or incomplete usage is shown as such, and references in front matter and directives are not found.
- English and German, chosen from the browser's `Accept-Language` header; `ForgeCmsAdminOptions.SupportedCultures` (default `en`, `de`) lets a host add languages shipped as satellite assemblies. Diagnostics and draft-check messages are built in the page language from the code and the named arguments of each entry; an unknown code, kind or missing value shows the English message.
- It also lets the signed-in admin preview drafts on the public site.

## Authentication is yours

The admin brings no sign-in. The host registers an authentication scheme and a policy; **without a policy the start fails** and a policy that only requires an authenticated user is rejected. Every address below the prefix needs the policy first.

An open admin circuit keeps the sign-in it started with. By default the admin does not recheck it: a role removed at the identity provider applies after a reload or a new sign-in. Register an `IAdminSignInValidator` (scoped) to have the admin ask the host every `SessionRevalidationInterval` (default 5 minutes, 1 minute to 1 hour); `null`, an error, a 30 second timeout, another subject, a failed policy or a missing role revoke the session, refuse every command and show a notice to sign in again. Pages already open stay readable until reload, the worst case is the interval plus 30 seconds, and the public draft preview and sign-out are plain HTTP requests covered only by the host's cookie validation. See the [documentation](../../docs/admin.md#open-sessions).

## Minimal usage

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
    o.RequirePolicy(p => p.RequireAuthenticatedUser().RequireClaim("role", "cms-admin", "cms-editor", "cms-author"));
    o.MapRoles("role", "cms-admin", AdminRole.Admin);
    o.MapRoles("role", "cms-editor", AdminRole.Editor);
    o.MapRoles("role", "cms-author", AdminRole.Author);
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

The policy lets users in; `MapRoles` decides what they may do (Author, Editor, Admin), see the admin documentation.

Call `UseForgeCmsSecurityHeaders()` in every host that maps the admin. With it the admin responses carry the full Content Security Policy; without it the admin sends only `Content-Security-Policy: frame-ancestors 'none'` (no framing, but no script or style restriction), see [Admin](https://github.com/dailydevops/forgecms/blob/main/docs/admin.md#response-headers-of-the-admin-pages).

Replace the cookie scheme with the real sign-in of your host before an editor uses it, and keep its cookie path at `/` so the draft preview works on the public addresses. The sample's development sign-in, which signs in every request, is not for production.

## Markdown editor

The body field is a CodeMirror 6 editor over the plain textarea (fallback when the script does not load), with the browser's spell check in the content language. Building it needs Node.js; see [docs/admin.md](../../docs/admin.md#markdown-editor). The bundled packages are MIT licensed; the build writes their notices to `editor.licenses.txt` next to the script (`_content/NetEvolve.ForgeCMS.Admin/`), and the package ships it.

## Documentation

- [Admin](https://github.com/dailydevops/forgecms/blob/main/docs/admin.md), including [Language](https://github.com/dailydevops/forgecms/blob/main/docs/admin.md#language)
- [Security guidance for operators](https://github.com/dailydevops/forgecms/blob/main/docs/security.md)
- [Diagnostics](https://github.com/dailydevops/forgecms/blob/main/docs/diagnostics.md)
- [Repository README](https://github.com/dailydevops/forgecms/blob/main/README.md)
