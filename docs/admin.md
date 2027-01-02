# Admin

`NetEvolve.ForgeCMS.Admin` is an interactive Blazor Server application that edits the content of the content store. It is mounted below a path prefix of your choice (`/admin` by default, `/cms` in the sample) and protected by one authorization policy that the host defines.

## What it does

| Screen | Address (below the prefix) | Function |
| --- | --- | --- |
| Dashboard | `/` | Start page with the navigation. |
| Content | `/content` | The collections of the site. |
| Collection list | `/content/<collection>` | Items with title, path and state (draft, in review, scheduled with its time in UTC, published). Filter by title or path, by state, show drafts only, page through the list, publish or unpublish an item, open it for editing, or create a new item. |
| New item | `/content/<collection>/new` | Title, slug, date (UTC), draft flag, permalink and Markdown body. The file is created as `<collection folder>/<slug>.md`; the slug allows lowercase letters, digits and single hyphens. |
| Edit item | `/content/<collection>/edit/<path>` | The same fields for an existing file. Delete with a confirmation. A preview pane renders the Markdown while you type (in a sandboxed frame). |
| Diagnostics | `/diagnostics` | The current content diagnostics, 50 per page, with a link to the editor of the affected file, see [Diagnostics](diagnostics.md). |
| Audit log | `/audit` | Admin only: the audit entries, newest first, 50 per page, see [Audit view](#audit-view). |

Further behavior:

- **Draft check before saving.** On save the admin checks the draft with the rules the site applies to stored content: the permalink (form and collisions with other items, including the page-local files that would move) and the internal links and asset references in the Markdown. An invalid or colliding permalink is an error and blocks saving. Broken links and asset references, and page-local files that could not follow the permalink (`AssetNotMoved`), are warnings; you can save anyway or go back. If the check cannot run, nothing is saved.
- **Publishing workflow.** The list shows the state of every item without reading files again: draft; in review (`draft: true` plus `status: review`); scheduled (`draft: false` and a valid `publishAt` after the host clock, shown as `yyyy-MM-dd HH:mm:ss UTC`); published. A `publishAt` that is invalid hides the item like a draft, so it counts as one. The editor of an existing item shows the state and the actions the role may use now: **Submit for review** and **Withdraw from review** (the owner, only while `publishing: review: true`; the Author's own draft), **Approve** and **Reject** (Publish right for approve, edit-any for reject; also for items left in review with the step off), and **Schedule** (Editor and Admin, a draft or scheduled item). Editor and Admin also have the field **Publish at (UTC)**: with **Approve** it schedules instead of publishing at once, with **Schedule** or **Save** it writes `publishAt`. Times are entered and shown in UTC; the label says so. A time that is not in the future is refused with a message. The actions work on the stored item, so unsaved edits must be saved first. Every action reads the rights and the review switch again before it sends, and the handlers refuse it anyway. Each refusal has its own text (no permission, changed meanwhile, gone, wrong state, invalid time); no exception text reaches the page. An item in review is read-only for an Author, and the list offers no publish toggle for items in review or scheduled.
- **Concurrent edits.** Every item has a version. When the file changed since it was opened, a dialog offers to reload or to overwrite.
- **Keeps what it does not edit.** Front matter keys the form does not show (`order`, `summary`, `slot`, your own keys) are written back unchanged. A new item gets a random `id`, which is written to its front matter.
- **Preview base address.** The preview frame is a separate document, so page-relative URLs (`photo.png`) would resolve against the admin page. The admin puts `<base href="...">` in front of the rendered preview with the public address of the saved item (`IContentRouteIndex.GetAddressAsync`, taken as the index returns it, with a language prefix where the index adds one). A new item, or an item without a public route (for example a collision), uses the overview address of its collection; without that address, or with an empty body, there is no `<base>`. The base is absolute: the origin of the admin request (`NavigationManager.BaseUri`, not the configured site `baseUrl`) plus the site-absolute address. A site-relative base is not enough, because Chromium requests a relative image in a `srcdoc` frame once against the base of the admin page (a 404 such as `/cms/photo.png`) before it applies the frame's own base. The preview frame appears only after this lookup has finished (the heading stays until then), so the DOM never holds the frame without its base; this does not stop the browser's first request, the absolute base does. A new item shows the frame at once. Only site-absolute addresses (`/...`, not `//...`) are used, HTML-encoded. Limits: (1) the address is the one of the *saved* file, so after you change the permalink the preview keeps the old base until you save; (2) the address is site-relative, so a site hosted below a path base (not `/`) resolves page-relative images below `/` in the preview, like absolute links in the rendered content; (3) the frame stays sandboxed without `allow-same-origin`, so the browser may not send the sign-in cookie for the frame and page-local images of a *draft* may not load in the preview (not verified in a browser; to be checked after the next quality run).
- **Roles.** What a user sees and may do depends on the role, see [Roles](#roles).
- **Insert asset (content editor).** Beside the body label (outside the editor toolbar) the button "Insert asset" opens a dialog that lists every asset below `media/` (paged, 20 per page, each one a button). The button is shown only when an asset store is registered and the item can be changed. An image needs an alternative text (the field is required: nothing is inserted without it); for any other file (PDF) the same field is the link text and defaults to the file name. The inserted Markdown is `![alt](/media/my%20pic.png)` or `[doc.pdf](/media/doc.pdf)`: site-absolute without host, every path segment encoded, and the text escaped (`\ [ ] < > * _ ` ! # | &`, line breaks and control characters become spaces). With a path prefix the same limit applies as for the preview of the assets page. The dialog can upload a file with the same rights and limits as the assets page; on success the new asset is inserted (an uploaded image without alternative text is stored but not inserted until the text is entered); a refusal shows a localized alert and inserts nothing. Escape and "Cancel" insert nothing. The reference goes to the cursor through `forgeCmsEditor.insertAtCursor`; without the editor script (plain textarea) it is appended to the end of the body and the preview follows.
- **Assets page.** The page `Assets` lists every asset below `media/` for every role (paged, 20 per page) and previews images as `<img>`; no other type is embedded. Every role can upload one file per action through the Blazor circuit (there is no HTTP upload endpoint). The stored name is built on the server from the browser's file name (lower case, only `a-z 0-9 . _ -`, inner dots defused, at most 100 characters, no reserved Windows names); the browser's content type is ignored. A taken name gets a counter suffix (`photo-2.png`, at most 20 tries) and the page shows the assigned name; nothing is replaced silently. Editor and Admin can replace an asset explicitly; the replace uses the version listed on the page, and a changed asset is reported as a conflict. The size limit is `Uploads.MaxBytes`, read through `IUploadLimits`; a file over it is refused while reading, and without a registered `IUploadLimits` every upload is refused. Every refusal (path, size, type, signature, scanner, permission, conflict) is a localized text, never exception or scanner text. Only the Admin role sees a delete button; the action checks the right itself and the core refuses every other role. Before deleting, a confirmation dialog asks `IAssetUsage` (at most `IAssetUsage.MaxLimit` = 100 paths, "and more" when more exist) and lists the content paths that use the asset (shown as plain text, never as markup). Only an answer with status `Current` and no users is shown as "not used"; `Stale`, `Incomplete`, `NotReady`, a failed query or no registered `IAssetUsage` make the dialog say that the usage is unknown or may be incomplete, and the delete still needs the explicit confirmation. The dialog always states that references in front matter and directives are not found. The focus starts on "Cancel" (the destructive button is never the default) and Escape cancels. The delete uses the version of the list; an asset that changed or is gone gives a localized conflict or not-found text, any other failure a general localized text. References that break through the delete show up in the diagnostics as usual.
- **Languages.** The admin is available in English and German, see [Language](#language).

## Authentication and policy

ForgeCMS does not sign anyone in. The host registers an authentication scheme and hands the admin a policy:

```csharp
builder.Services.AddForgeCmsAdmin(o =>
{
    o.RequirePolicy(p => p.RequireAuthenticatedUser().RequireClaim("role", "cms-admin", "cms-editor", "cms-author"));
    o.MapRoles("role", "cms-admin", AdminRole.Admin);
    o.MapRoles("role", "cms-editor", AdminRole.Editor);
    o.MapRoles("role", "cms-author", AdminRole.Author);
});
```

- A policy is the entrance; the **role mapping** is a second, mandatory setting, see [Roles](#roles). A signed-in user without a mapped role gets `403` at every address below the prefix; anonymous callers stay `401`.
- There is **no default policy**. Without a call to `RequirePolicy` the start fails with an `OptionsValidationException` ("the admin is fail-closed and has no default policy").
- The policy always requires an authenticated user and must add at least one more requirement (a role, a claim, a custom requirement). A policy that only requires authentication is rejected with an `InvalidOperationException`, so that a public sign-in provider cannot turn "any user" into "an admin".
- The policy applies to every address below the prefix: the screens, the sign-out endpoint, the Blazor hub (`<prefix>/_blazor`) and the framework files below the prefix. Anonymous callers get `401`, signed-in callers without permission `403`. This is also true for an address that no screen matches, so existing and missing admin addresses look the same to them. Only the files in the static web asset manifest stay public, because the shell needs them before the sign-in.
- The sign-out button posts to `<prefix>/sign-out` (antiforgery protected) and signs out of the host's default scheme, then redirects to `/`.
- The admin's policy and the role mapping together also decide who may preview drafts on the public site, see [Draft preview](host-api.md#draft-preview-ipreviewauthorizer).

The sample uses a development handler that signs in everybody; read the warning in [Security](security.md#the-samples-development-sign-in).

## Roles

`MapRoles(claimType, claimValue, params AdminRole[] roles)` maps a claim of the sign-in to one or more roles. Call it once per claim value; a user who matches several mappings holds the union of the roles. At least one mapping is required (a missing mapping stops the start with an `OptionsValidationException`), at most 64 mappings are accepted, claim type and value have 1 to 256 characters. A claim value is compared exactly (case-sensitive).

Admin includes Editor and Editor includes Author. The rights (`CmsRight`) behind the roles are fixed:

| Action | Author | Editor | Admin |
| --- | --- | --- | --- |
| Create a draft | yes | yes | yes |
| Edit and delete own drafts | yes | yes | yes |
| Upload a new asset | yes | yes | yes |
| Publish, change published content | no | yes | yes |
| Read all content, including drafts and their preview | yes | yes | yes |
| Edit and delete all content | no | yes | yes |
| `_index.md`, the keys `cascade`, `slot`, `permalink`, `owner`, `author`, `authors`, `publishAt` | no | yes | yes |
| Replace an existing asset | no | yes | yes |
| Diagnostics page | no | yes | yes |
| Audit view (`ManageSettings`) | no | no | yes |
| Delete an asset, settings, migration | no | no | yes |

The enforcement lives in the command handlers of the core, which ask the admin's authorizer; the admin only hides what the role cannot do (the publish switch and permalink field, delete buttons, the diagnostics page and its link) and shows a note when a command is refused. Every mapped role reads all content: the collection list shows every item to every role. For an Author, an item opens read-only (no save, publish or delete action) unless it is an own draft without a reserved key; that covers items of others, items without owner, own published items and own drafts with a reserved key. Handlers that are reached anyway do nothing in a read-only form, and the commands refuse every write the role may not do. Every mapped role previews all drafts on the public site, including files beside them and redirects of them.

The roles are read from the authentication state on every action and never kept beyond it. In a Blazor Server circuit that state is the sign-in captured when the circuit started; ASP.NET Core does not renew it by itself. By default the admin does not recheck it: a role removed at the identity provider applies only when the user loads the admin again or signs in again. To shorten that, register an `IAdminSignInValidator` (see [Open sessions](#open-sessions)).

### Open sessions

The host registers an `IAdminSignInValidator` (scoped or singleton) to make the admin recheck the sign-in of every open circuit:

```csharp
builder.Services.AddScoped<IAdminSignInValidator, MyCookieRevalidator>();

builder.Services.AddForgeCmsAdmin(o =>
{
    // ...
    o.SessionRevalidationInterval = TimeSpan.FromMinutes(5); // default; 1 minute to 1 hour
});
```

`ValueTask<ClaimsPrincipal?> RevalidateAsync(ClaimsPrincipal current, CancellationToken cancellationToken)` returns `null` when the sign-in ended, otherwise the user to use from now on (refreshed claims). The admin never trusts the result blindly: it runs the admin policy and the role mapping on the returned user again (the same rule that guards the entry) and requires the same subject (`sub`, else the name identifier claim). A new role applies to the next command, a lowered one too.

- **Timer.** One per circuit, started when the circuit opens and stopped when it closes. State changes and reconnects do not reset it. It uses the registered `TimeProvider` (the system clock unless the host registered another).
- **Fail closed.** `null`, an exception, no answer within 30 seconds (fixed), another subject, a failed policy or a missing role end the session. A provider that cannot take a new state (it does not implement `IHostEnvironmentAuthenticationStateProvider`, as the standard `ServerAuthenticationStateProvider` and the revalidating providers derived from it do) cannot apply a refreshed sign-in either, so the session ends at the first check. Logs carry the exception type only, never claims or messages.
- **End of the session.** The circuit is marked as revoked: from then on the actor service answers no actor and the authorizer grants no right, so every command and every admin handler is refused, and the authentication state is set to anonymous where the provider allows it. A notice (English and German) asks the user to copy unsaved text and sign in again, with a plain link that loads the page again. There is no automatic redirect and no deliberate exception, so text in an open editor stays in the page. The host's `AuthenticationStateProvider` is never registered or replaced by the admin.
- **Residual.** Pages that are already open stay readable until the user reloads; only writes and further commands are refused. The worst case between a removal at the identity provider and the effect is the interval plus the 30 second timeout.
- **Without a validator** no timer runs and nothing changes. The public draft preview and the sign-out endpoint are plain HTTP requests, not circuit actions: only the host's own cookie validation covers them.
- **Not proven by the tests:** the end of a real circuit and a reconnect need a browser. The tests drive the circuit handler directly with a controllable clock.

The stored owner is the stable subject identifier (`sub`, else the name identifier claim). A sign-in without one cannot write. Files changed directly on disk or through git bypass all checks.

### Cookies and antiforgery

The admin sets the antiforgery cookie of ASP.NET Core (`.AspNetCore.Antiforgery.*`) on its pages. The authentication cookie, if your scheme uses one, belongs to the host. ASP.NET Core data protection protects the antiforgery token; the key ring and its storage are the host's responsibility.

### Response headers of the admin pages

**Call `UseForgeCmsSecurityHeaders()` in every host that maps the admin.** The admin switches off the `frame-ancestors 'self'` header that Blazor would add to its pages, so the full default policy of [Security](security.md#content-security-policy) applies to the admin responses (pages, `401`, `403`, `404`, framework files), including `frame-ancestors 'none'`. Admin pages also send `Cache-Control: no-cache, no-store, max-age=0`.

Without `UseForgeCmsSecurityHeaders()` the admin sends only `Content-Security-Policy: frame-ancestors 'none'`. That keeps the admin from being framed, but there is no `script-src`, `style-src`, `object-src` or `base-uri` restriction and none of the other headers (`X-Content-Type-Options`, `Referrer-Policy`, `Strict-Transport-Security`). The admin does this only when the response has no `Content-Security-Policy` header yet. A header your host sets is kept as it is.

`ForgeCmsHttpContextItems.SecurityHeadersApplied` (in `NetEvolve.ForgeCMS.Abstractions.Hosting`) is how the admin knows that the middleware is present. The middleware sets it on every request it handles. Do not set it in your host: if you do without the middleware, the admin sends no header at all and the framing protection is gone.

The admin does not use Blazor's default reconnect display, because that one injects an inline style, which `style-src 'self'` blocks. It has its own display, styled by `admin.css`, a stylesheet of the admin package served below the admin prefix (`<prefix>/_content/NetEvolve.ForgeCMS.Admin/admin.css`). The stylesheet is public: like the other files in the static web asset manifest, it is served without sign-in, because the shell needs it before the sign-in. The display shows the state while the connection is lost or being restored. When the server paused the session, or reconnecting failed or was rejected, it offers a link to reload the admin. There is no retry button.

## Markdown editor

The body of a content item is edited in a CodeMirror 6 editor with Markdown highlighting and a toolbar (bold, italic, heading, link, quote, code, bulleted and numbered list; the shortcuts `Ctrl`/`Cmd`+`B`, `I`, `K` and `E` do the first, second, fourth and sixth). The `<textarea id="body">` stays in the page and is the source of truth: the editor writes every change back into it and fires a native `input` event, so preview, save and the conflict check work as they do without the editor.

- **Fallback.** The editor is one script (`editor.js`) and one stylesheet (`editor.css`) served from the same origin below `<prefix>/_content/NetEvolve.ForgeCMS.Admin/`. If the script does not load (blocked, offline, or built without Node), the plain textarea is shown and stays fully usable; the toolbar is hidden then.
- **Spell check.** The browser's own spell check runs (`spellcheck="true"`) with the language of the content: the language of the item, else the default language of the site, else the admin UI culture. There is no server-side checker.
- **Large bodies.** Blazor sends the whole text with every change, and the circuit closes on a message above SignalR's receive limit (32 KB by default). The limit is not raised: it is a setting of every Blazor Server hub of the host, not only of the admin. Instead `body.js` keeps a value above 12,000 bytes (as JSON) from Blazor's `input` event and sends it in parts of at most 4,096 characters. The editor accepts up to 1,000,000 characters; a longer text shows a message and cannot be saved, nothing is cut off. Saving is also refused while parts of a text are missing. Without the editor script the plain textarea works the same way. The options field of the import page is not sent in parts; it is limited to 2,500 characters.
- **Keyboard.** `Tab` and `Shift`+`Tab` leave the editor (no keyboard trap); the toolbar consists of real buttons with text labels; the editor is named by the label of the field. A read-only item (see [Roles](#roles)) is read-only in the editor too and the toolbar is disabled.
- **For plugins and pages.** After the script has loaded, `forgeCmsEditor.insertAtCursor(text, id = "body")` (also the module export `insertAtCursor`) inserts text at the cursor of the editor, replacing the selection. It returns `false` when there is no editor or it is read-only.

### Building the editor (Node prerequisite)

The script is not checked in. The build of `NetEvolve.ForgeCMS.Admin` runs `npm ci --ignore-scripts` (only when `package-lock.json` is newer than `node_modules`) and then esbuild in `src/NetEvolve.ForgeCMS.Admin/Editor/`, and writes the two files to `obj/editor/`. Node.js (with npm) is therefore a build prerequisite of this package, not of your site that only references the published package, which contains the built files.

| `ForgeCmsRequireEditorBundle` | Without `npm` on the `PATH` |
| --- | --- |
| `false` (default) | The build skips the editor with a high-importance message (not a warning); the solution builds, tests stay green and the admin shows the plain textarea. |
| `true` (default when `CI` or `GITHUB_ACTIONS` is set, or when `dotnet pack` runs) | The build fails, so a package without the editor is never published. |

A failing `npm ci` or bundle step with `npm` present is always an error. Set the property on the command line, for example `dotnet build -p:ForgeCmsRequireEditorBundle=true`.

## Language

The admin speaks the language of the browser. Inside its own pipeline branch it reads the `Accept-Language` header and picks the best match of `ForgeCmsAdminOptions.SupportedCultures`. The default list is `en` and `de`. Everything else, including a malformed or oversized header, falls back to English. English is always available, even when you remove it from the list. The admin looks at no other source: there is no culture cookie, no query parameter and no language switch. The host pipeline and the public site are not touched; the admin does not change the culture of any request outside its prefix.

The language stays the same in the interactive session after the first click; an integration test against the real Blazor hub covers this. The `lang` attribute of the admin document is the selected culture (`en`, `de`, or the name you added).

**Diagnostic texts are localized.** The warnings on the diagnostics page and in the draft check before saving (broken link, invalid permalink and so on) are built in the page language from the code and the named arguments of each entry, see [Arguments of the codes](diagnostics.md#arguments-of-the-codes). Values from content are shown encoded. An entry with an unknown code, an unknown `kind` or `reason`, or a missing value (for example from a foreign store or a plugin) shows its English message; system error texts stay untranslated.

### Audit view

The page `/audit` and its menu entry belong to the right `ManageSettings`, which only the Admin role holds. Author and Editor get the same answer as for an unknown admin address ("Page not found"), no menu entry and no data; the page never reads the store for them. A direct request (address typed or followed, any casing, trailing slash or query string) is answered before the page renders with exactly the plain 404 of an unknown address (same status, headers and body); inside an open session the router renders the same not-found markup, including the focus element, so the two answers are byte for byte equal. The audit page carries the public `[RequiresAdminRight(CmsRight.ManageSettings)]` attribute, the same mechanism a [plugin page](plugins.md#admin-pages) uses; the router checks the attribute on every navigation and the request step before rendering. If the check fails for any reason the answer is the 404. The diagnostics page keeps its visible "not permitted" answer. The right is read again (actor and authorizer) when the page opens, on every page change, on every filter change and right before every read; a refused or failing check means no store call, and a right removed during the session takes effect with the next action.

- **Content.** The entries of [`IAuditStore`](audit.md), newest first, 50 per page ("Page N", previous and next; there is no total count). The columns are time, source (`Admin` or "File system"), user ID in full, action, target type, path, target ID and version. Every value is shown as encoded text, never as markup or link. An entry without a user (a change found in the file system) shows a placeholder. Going past the contract's skip limit (1,000,000 entries) is not possible: "Next" is disabled and a note asks to narrow the filter.
- **Filters** live in the form only, nothing in the address: a time range (two date-time fields, start inclusive, end exclusive), the user ID and the target type. Invalid input (not a date, an end that is not after the start, a user ID with white space, control characters or more than 256 characters) gives a localized message and no read.
- **Times** are shown and entered in UTC and marked as such (`2031-05-06 07:08:09 UTC`), in both languages.
- **Skipped lines.** The store skips lines it cannot read (damaged, cut off, too long) and only logs them. The view does not show them. A very large log is searched only in a bounded part (the newest data, about 256 MiB per read); the page says so.
- **Read errors.** When the store cannot read, the page shows a neutral message in an alert and keeps the form, the paging and the navigation usable; no exception text reaches the page.

### Adding a language

Texts live in resource files next to the components: `Shell/AdminResources.resx`, `Content/ContentResources.resx` and `Diagnostics/DiagnosticsResources.resx` and `Audit/AuditResources.resx`. The neutral file is English; `*.de.resx` is German. To offer another language:

1. Ship the texts as satellite assemblies for the admin's three resource types (`NetEvolve.ForgeCMS.Admin.Shell.AdminResources`, `...Content.ContentResources`, `...Diagnostics.DiagnosticsResources`, `...Audit.AuditResources`) with the usual .NET mechanism, for example `*.fr.resx` files compiled into `NetEvolve.ForgeCMS.Admin.resources.dll` in a `fr` folder next to the admin assembly. A key that is missing in your language falls back to English.
2. Add the culture name to the option:

```csharp
builder.Services.AddForgeCmsAdmin(o =>
{
    o.RequirePolicy(p => p.RequireClaim("role", "cms-admin"));
    o.MapRoles("role", "cms-admin", AdminRole.Admin);
    o.SupportedCultures.Add("fr");
});
```

`SupportedCultures` is checked at startup. Every entry must be a valid culture name (letters, digits and hyphens, for example `pt-BR`), there are at most 32 entries, and `en` is added if missing. An invalid value stops the start with an `OptionsValidationException`.

### Rule for new admin texts

Every later issue that adds an admin text follows this rule:

- Add the key to the neutral `.resx` of the same folder **and** to the `.de.resx` next to it. Do not put a text into a component as a literal.
- Never rename or move an existing key; add a new one instead.
- German is formal ("Sie"), proper German with umlauts (UTF-8, no `ae`/`oe`/`ue` substitutes), and uses the established terms: *Eintrag* (item), *Entwurf* (draft), *veröffentlichen* (publish), *zurückziehen* (unpublish), *Inhalte* (content). A key that exists in both the content and the diagnostics resources has the same German text in both.
- Keep every `{0}`-style placeholder and give the translator the whole sentence: no concatenation of text pieces (word order differs between languages). Use a placeholder instead.
- The resource test (`ResourceCompletenessTests`) discovers all `*.resx` files of the admin project and fails on a missing or extra key, an empty German value or different placeholders. A new resource file needs its `.de.resx`.
- Add a German snapshot for a new page.

## Machine pre-translation

With a translation provider registered, the admin offers **Translate** (address `/translate`, optionally `?path=blog/hello.md`). It creates a new draft variant of an existing item in another language of `site.languages`. The edit page of a saved item links to it with the item's path. It needs the same right as creating content (`CmsRight.CreateDraft`). Without a registered provider the entry is not shown and the page explains how to register one.

Register one or more providers on the ForgeCMS builder; API keys belong to the host configuration, never to the content:

```csharp
builder.Services.AddForgeCms().AddTranslationProvider<MyTranslationProvider>();
```

A provider implements `ITranslationProvider` (`Name`, `TranslateAsync`). It receives plain text segments made by `TranslationDocument`; fenced code blocks, directives (`:::name`), URLs, link destinations, inline code, front matter keys and template syntax (`{{ }}`, `{% %}`) are never sent. It returns exactly one translated segment per segment, or a failure reason.

The flow has a confirmation step that names the provider, the language pair and the amount of text (segments, words, characters). Nothing is sent before the user confirms. The result is always saved as a draft through the normal save command (authorization, audit, events, revisions). An existing variant is never overwritten; a language that already has the variant is shown as unavailable. The variant path follows the layout of the source (language folder or file suffix). The translated front matter values are `title`, `description`, `summary`, `excerpt` and `subtitle`; the keys `permalink`, `slot`, `cascade`, `owner`, `author(s)`, `publishAt`, `status` and `review` are not copied.

### Translation providers

Three provider packages are available; each reads its settings from the host configuration (the key never from content, never logged, never part of a failure reason). The provider is checked at host start: a missing key or an invalid address stops the host.

| Package and registration | Configuration section | Keys (default) |
| --- | --- | --- |
| `NetEvolve.ForgeCMS.Translation.DeepL`, `AddDeepLTranslation()` | `ForgeCms:Translation:DeepL` | `ApiKey` (required), `BaseUrl` (`https://api.deepl.com`; `https://api-free.deepl.com` for the Free plan), `Timeout` (30 s) |
| `NetEvolve.ForgeCMS.Translation.Azure`, `AddAzureTranslation()` | `ForgeCms:Translation:Azure` | `ApiKey` (required), `Region` (none), `Endpoint` (`https://api.cognitive.microsofttranslator.com`), `Timeout` (30 s) |
| `NetEvolve.ForgeCMS.Translation.AI`, `AddAiTranslation()` | `ForgeCms:Translation:AI` | `ModelId` (the default of the chat client), `MaxBatchCharacters` (6000); the host registers an `IChatClient` and its credentials itself |

The provider names shown in the confirmation step are `DeepL`, `Azure Translator` and `AI`. See the README of each package for details.
