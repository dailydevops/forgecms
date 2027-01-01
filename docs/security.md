# Security guidance for operators

This page states what ForgeCMS does for you and what you must do. Read it before you put a host on a network that other people can reach.

## The sample's development sign-in

> [!WARNING]
> The sample's development sign-in is **not for production**. In `Development` the sample registers `DevelopmentAuthHandler`, which signs **every** request in as the user `dev-user` with the admin role (in `Development` the setting `Sample:DevelopmentAuth:Role` with `admin`, `editor` or `author` chooses another role), without any credentials. Anyone who can reach the port can use the admin and see every draft.

The sample refuses to run it elsewhere: the handler is registered only when the environment is `Development`, and the configuration key `Sample:DevelopmentAuth:Enabled` makes the start fail in any other environment. Outside `Development` the sample uses a placeholder cookie scheme that nobody can sign in to, so protected requests answer `401` or `403`. Do not copy the handler into your host. Do not start a server with `ASPNETCORE_ENVIRONMENT=Development` or `--environment Development` that is reachable by others.

## The admin needs a real authentication scheme and a policy

- Register a real authentication scheme (for example OpenID Connect with your identity provider) and a policy that names who may edit, see [Admin](admin.md#authentication-and-policy). There is no default policy and the admin does not start without one.
- Map the claims of your identity provider to the roles with `MapRoles`; give people the lowest role that does their work. Make the policy specific (a role or a claim that only your editors have). A policy that only requires an authenticated user is rejected by the admin.
- Every address below the admin prefix needs the policy, including addresses that do not exist; anonymous callers get `401`, others `403`.
- Use HTTPS. The admin and the sign-in carry credentials and the antiforgery token.
- Keep the data protection key ring of the host persistent and protected, as for any ASP.NET Core application that uses antiforgery or cookies. Public pages that contain a form also use antiforgery: the antiforgery cookie is set only on those pages and on the form POST, never on other public pages (see [Forms](forms.md#operating-notes)). Such responses carry `Set-Cookie`, so they are never compressed or stored (see [Compression and caching](#compression-and-caching)).

## The auth cookie must cover the whole site

Draft preview happens on the public addresses of the site, not below the admin prefix. A signed-in editor sees a draft only if the browser sends the sign-in cookie to that address and the admin policy accepts the user. Keep the cookie path at `/` (the default of ASP.NET Core cookie authentication) and do not scope the cookie to the admin prefix. A draft preview is sent with `Cache-Control: no-store, private`, no `ETag`, and is never compressed; keep shared caches in front of the site from storing it.

Anyone who the preview authorizer permits can read unpublished content. If you register your own `IPreviewAuthorizer`, answer `true` only when you positively established the permission, see [Host API](host-api.md#draft-preview-ipreviewauthorizer).

## Content Security Policy

`UseForgeCmsSecurityHeaders()` sends these headers on every response of the host:

| Header | Value |
| --- | --- |
| `Content-Security-Policy` | `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| `Strict-Transport-Security` | `max-age=31536000; includeSubDomains`, only on HTTPS requests and only outside `Development` |

- The policy has no nonce and no `'unsafe-inline'`. The default theme needs neither: its stylesheet and scripts are files of the site.
- A host can only **add** sources through `SecurityHeaderOptions`; it cannot replace the policy. `DefaultSources`, `ScriptSources`, `StyleSources`, `ImageSources` and `FormActionSources` extend the directives of the same name. `FontSources`, `ConnectSources`, `MediaSources` and `FrameSources` create their directive (`'self'` plus your sources) only when you add an entry.
- A source that is empty or contains white space, a control character, `;` or `,` is ignored with a warning, so a value never adds a directive. A source such as `'unsafe-inline'` is a legal source and is accepted: that is your decision.
- A [plugin](plugins.md#content-security-policy-sources) may add sources too, but only to `ImageSources`, `FontSources`, `MediaSources`, `ConnectSources`, `FrameSources` and `ScriptSources`, and only as an exact origin `https://host` or `https://host:port`. Anything else is rejected when the plugin is registered, so a plugin can never add a style, default or form-action source, a keyword such as `'unsafe-inline'`, a wildcard, `http:`, `data:`, a path or an IP address. A plugin that names a script origin hands that origin's code the run of every page, including the admin (the policy is the same for both), and there is no subresource integrity. Check what a plugin adds before you install it; it is listed in the plugin's README together with the data it sends.
- A header that is already on the response is kept and a warning is logged. This is the rule for a header your host sets. The admin does not set one with the middleware present: it disables Blazor's own `frame-ancestors 'self'` header, so the policy above applies to the admin responses as well. Call `UseForgeCmsSecurityHeaders()` in every host that maps the admin; without it the admin sends only `Content-Security-Policy: frame-ancestors 'none'`, see [Admin](admin.md#response-headers-of-the-admin-pages).

### The admin editor under this policy

The Markdown editor of the admin is a script and a stylesheet of the admin package, loaded from the same origin (`<prefix>/_content/NetEvolve.ForgeCMS.Admin/editor.js` and `editor.css`). The policy above stays as it is: no nonce, no `'unsafe-inline'`.

- CodeMirror normally injects its style rules as a `<style>` element, which `style-src 'self'` blocks. The build therefore patches the style library (`style-mod`) inside the bundle so that it injects nothing, collects all rules by running the bundle once in Node, and writes them to `editor.css`. The editor sets only CSSOM properties (`element.style.cssText`), no `style` attributes in markup, no `eval`, no inline script or handler. The page itself has no inline script, style or handler either (tests assert this).
- Supply chain: the editor packages are pinned to exact versions in `package.json`, with integrity hashes in `package-lock.json`, installed with `npm ci --ignore-scripts` (no install scripts run), and bundled at build time. `node_modules` and the bundle are not committed. Renovate groups `@codemirror/*`, `@lezer/*` and `esbuild` into one pull request that is never merged automatically.
- Licenses: all bundled packages are MIT licensed, which requires their copyright and license notice to travel with every copy. The build writes `editor.licenses.txt` (name, version and full license text of every package in the bundle, taken from the esbuild metafile, sorted by name) next to the script, ships it as a static web asset and in the NuGet package, and fails if a bundled package has no license file. The first line of `editor.js` points to it.

## Raw HTML in Markdown

Markdown may contain HTML, and by default ForgeCMS renders it as written: `<script>`, event handler attributes (`onclick`), inline `style` attributes, and links with any scheme in raw `<a href>` tags all end up in the page. ForgeCMS does not sanitize them.

What the default policy tells the browser to block: inline scripts and event handler attributes (`script-src 'self'`), inline styles and `style` attributes (`style-src 'self'`), scripts, styles and images from other origins, plugins (`object-src 'none'`), a `<base>` that points to another origin, forms that post to other origins, and framing of your pages. It does not cover markup that needs none of that: forms that post to your own origin, links to other sites, a `<meta http-equiv="refresh">`, or content that looks like something it is not.

So:

- Only people you trust may write or edit Markdown, and only they may be in the admin policy.
- Do not add `'unsafe-inline'` to the script or style sources unless you accept the consequences.
- Set `ForgeCmsOptions.DisableHtml = true` when the authors of your content should not be able to publish markup. Raw HTML is then shown as text.
- Links and images in Markdown syntax with a scheme other than `http`, `https` or `mailto` are neutralized to `#`; this does not apply to raw HTML.

## The external link check

The optional external link check (`ForgeCmsOptions.ExternalLinkCheck`, **off by default**, see [Diagnostics](diagnostics.md#the-external-link-check)) is the only place where the core sends requests to addresses taken from content, so the server could be made to request internal addresses. These rules are fixed in code; no option, configuration key or service widens or disables them:

- **Which links.** Only links of published content, only `http` and `https` (`//host` counts as `https`). A link with user information, with an IP address as host (public ones included) or with a port other than 80 and 443 is never requested.
- **Which addresses.** The decision is made on the **resolved** address in the connect step (`SocketsHttpHandler.ConnectCallback`), not on the text of the link, so DNS tricks and redirects cannot get around it. The connection goes to the validated address, with no second resolution. Only public addresses are allowed; blocked are `0.0.0.0/8`, `10.0.0.0/8`, `100.64.0.0/10`, `127.0.0.0/8`, `169.254.0.0/16`, `172.16.0.0/12`, `192.0.0.0/24`, `192.0.2.0/24`, `192.88.99.0/24`, `192.168.0.0/16`, `198.18.0.0/15`, `198.51.100.0/24`, `203.0.113.0/24`, `224.0.0.0/4`, `240.0.0.0/4` and `168.63.129.16/32`. An IPv4-mapped IPv6 address is judged as IPv4. IPv6 is allowed only inside `2000::/3` without `2001::/23`, `2001:db8::/32`, `2002::/16` and `3fff::/20`. If a DNS answer contains even one blocked address the whole host is refused.
- **Redirects** are followed by hand, at most 5; every hop passes all rules again with a new request and no copied headers; a redirect from `https` to `http` is never followed.
- **Nothing sent, nothing read.** No proxy, no cookies, no credentials, no `Referer`, TLS validation always on. The body of an answer is never read, nothing of an answer is ever shown or logged.
- **Own handler.** The service owns its handler; it does not use `IHttpClientFactory` and does not touch the `HttpClient` setup of your host.

If your site must not make outgoing requests at all, leave the option off. The check is meant for hosts that may reach the public internet; allow-list its outgoing traffic at the network level as well if your policy requires it.

## Uploads and content files are untrusted

Everything below the content root is data an editor or an upload can control, so the stores treat it that way:

- **Paths.** Content and asset paths are validated: no absolute path, no `..`, no backslash, no symbolic link below the root. Request paths never reach the file system directly; they are only looked up in what was indexed.
- **Assets.** Markdown, YAML, companion and dot files are never served, so your sources and `forgecms.yaml` stay private. Only types on the allow-list are served inline; everything else, including SVG, is delivered as a download with `X-Content-Type-Options: nosniff`. Delivery does no content sniffing: a file named `x.png` is served as `image/png` whatever its bytes are, which is why the content of every upload is checked when it is written (next item). The store has its own size limit, `FlatFileOptions.MaxAssetBytes`.
- **Upload check.** Every `SaveAsset`, from the admin, a plugin or host code, passes one content check in the core after the permission check and before the asset store; there is no flag to skip it. Every file an [import](import.md#assets) stores passes the same check, in a dry run too. (1) The path must lie below `media/` (compared exactly, so `Media/` is refused). (2) The extension selects the expected type: `png`, `jpg`/`jpeg`, `gif`, `webp`, `avif` or `pdf`, compared without regard to case and taken from the last dot only; any other extension, SVG included, is refused. (3) The content is read into memory only, at most `Uploads.MaxBytes` plus one byte (default 10 MB, at most 100 MB); a larger file is refused. (4) The leading bytes must match the signature of exactly that type (PNG, JPEG `FF D8 FF`, GIF87a/89a, WebP `RIFF....WEBP`, AVIF: an `ftyp` box of at most 256 bytes with brand `avif` or `avis`, PDF `%PDF-` at the start); nothing beyond the signature is parsed. The media type the caller claims is ignored; the type handed to the store comes from the verified signature. (5) Every registered `IUploadScanner` must report the content clean. A refusal throws `UploadRejectedException` with a fixed `UploadRejectionReason`, writes a log entry with the sanitized path and stores nothing. The check validates; it does not rename (an `x.php.png` with PNG content is accepted as it is). The admin and other upload callers normalize the client file name first with the public helper `UploadNameNormalizer` (`NetEvolve.ForgeCMS.Abstractions.Assets`: `NormalizeFileName`, `TryBuildPath`); the admin never sends a client name to the store as it is, and its assets page offers upload as a Blazor circuit action only (no HTTP upload endpoint), reads the size limit from `IUploadLimits` so that the browser stream stops at it, and renders only image types as `<img>`. Deleting an asset in the admin is offered to the Admin role only (the page action checks `DeleteAsset` itself, the core checks it again) and uses the version of the list. The confirmation lists the content that uses the asset from `IAssetUsage`; that list is a hint with a limit: references in front matter and directives are not found, and only a `Current` answer without users counts as unused. Paths in the dialog are rendered encoded. The check is not a virus scan: a valid image can still be malicious for a vulnerable viewer. Register a scanner for that.
- **Scanner (`IUploadScanner`).** Without a registered scanner nothing is scanned. With several, all must pass, in registration order, and the first failure ends the check. A scanner that throws, or does not answer within `Uploads.ScannerTimeout` (default 30 seconds, at most 5 minutes), refuses the upload (fail closed) and is logged as an error; a cancellation by the caller still propagates. The reason a scanner gives is cut, stripped of control characters and written to the log only, never shown to a user.
- **The content root is the trust boundary.** Whoever can write files there controls the site. Do not make the content root writable for people you do not trust, and do not place secrets in it. A symbolic link inside the content root is ignored; the root itself may be a link.
- **Static export.** The output directory must not be, contain or lie inside the content root, the application directory or the host's content root path. It must not be a symbolic link or junction or have one anywhere on its path; it is refused, not resolved. Nothing is ever deleted. See [Static export](static-export.md).

## Permissions in commands

Every writing command (`SaveContent`, `DeleteContent`, `SaveAsset`, `DeleteAsset`, and the review commands `SubmitContentForReview`, `WithdrawContentFromReview`, `ApproveContent`, `RejectContent`) checks the permission itself, in its handler and before it touches a store. Whoever holds a mediator cannot bypass it.

- **Fail closed.** Without a registered `ICmsAuthorizer`, without a registered `ICurrentActorService`, with an actor service that answers no actor or throws, and with an authorizer that throws, the command is refused with `PermissionDeniedException`. This also holds for hosts without the admin package; they register their own authorizer and actor service, see [Host API](host-api.md#permissions-for-commands).
- **The actor comes from the server.** `ICurrentActorService` reads the authentication of the current request or circuit. It is never a field of a command, a header or a form value. The actor carries only the stable subject identifier of the sign-in (for example the `sub` claim), never a name or an e-mail address.
- **The closed list of permissions** (`CmsRight`): `CreateDraft`, `EditOwn`, `EditAny`, `Publish`, `DeleteContent`, `UploadAsset`, `DeleteAsset`, `ViewDiagnostics`, `ManageSettings`. The core asks the authorizer for exactly these; mapping roles to them is the job of the authorizer.
- **Rules for an actor without `EditAny`.** New items only as drafts (publishing needs `Publish`); updates only of existing own drafts, never of published content, never of content of others or without an owner; no `_index.md` (the file name is compared without regard to case); none of the front matter keys `cascade`, `slot`, `permalink`, `publishAt`, `owner`, `author`, `authors` at the top level (compared without regard to case), because they could publish whole sections, take over addresses or forge ownership. A create never overwrites an existing item. Uploading an asset needs `UploadAsset` (and passes the upload check above) and only creates: replacing an existing asset needs `EditAny`. An actor without `EditAny` is refused when an asset exists at the path, when the command carries an expected version, and when the store reports a conflict for a path whose exact spelling finds nothing (another spelling on a case-insensitive file system); in every case before bytes are written and with the same answer. An update whose exact path finds no item is refused, so another spelling of a path on a case-insensitive file system cannot reach an existing file. Deleting an own draft is covered by `EditOwn`; deleting anything else needs `DeleteContent`. With the review step on (`publishing: review: true`), such an actor also cannot set `status` or `draft: false` and cannot change an item in review; only the review commands move an item through the review, each with its own right check (see [Content: Review step](content.md#review-step)).
- **The owner is set by the server.** On create it is the subject identifier of the actor; on update the stored owner is kept; a value sent by the client is ignored. Content without owner (existing files, files written by hand) counts as foreign.
- **Events carry the subject identifier.** `ContentChanged.SubjectId` and `AssetChanged.SubjectId` name the actor; the file watcher publishes without one.
- **Preview.** `IPreviewAuthorizer.MayPreviewAsync(HttpContext, ContentItem, CancellationToken)` lets an authorizer decide per draft page, for example only for the owner. There is no default implementation: every authorizer decides per item. A file beside a draft page and a redirect of a draft are decided through the page they belong to; where no page can be determined the answer is "not found".

The admin package registers one authorizer and one actor service. The actor exists only for a user who passes the admin policy, holds a mapped role and carries a `sub` (or name identifier) claim. The authorizer maps the roles to rights (Author, Editor, Admin, see [Admin: Roles](admin.md#roles)) and reads the authentication state on every question, so a change of the state applies to the next command. Every mapped role reads all content and previews all drafts; the admin pages additionally hide what a role cannot do (an Author gets foreign items read-only); that is convenience, the commands decide.

The admin needs a role mapping (`MapRoles`) in addition to its policy: a signed-in user without a mapped role gets `403` below the prefix, and a missing mapping stops the start. In a Blazor Server circuit the authentication state is the one captured at the start of the circuit; a role removed at the identity provider applies when the host's authentication state provider reports a change or the user signs in again. A host that registers an `IAdminSignInValidator` makes the admin recheck every open circuit (default every 5 minutes, 1 minute to 1 hour, option `SessionRevalidationInterval`); `null`, an error, no answer within 30 seconds, another subject, a failed policy or a missing role then revoke the session (fail closed): commands are refused and a notice asks the user to sign in again. Worst case until a removal takes effect: the interval plus 30 seconds. Pages already open stay readable until reload. Without a validator nothing is rechecked. The public draft preview and the sign-out endpoint are plain HTTP requests that only the host's cookie validation covers. See [Admin: Open sessions](admin.md#open-sessions).

**Files changed directly on disk or through git bypass all of these checks.** The content root is the trust boundary (see above): the checks protect the commands, not the files.

## Audit log

The core writes one audit entry for every successful change of content or assets and for every change of `forgecms.yaml` that the file watcher reports (see [Host API](host-api.md#audit-log-iauditstore)).

- **Recorded:** time (UTC), the stable subject identifier of the actor, the source (`Admin` or `FileSystem`), the action, the kind and path of the target, the target id and the new version.
- **Not recorded:** IP address, user agent, name, e-mail address, content, and refused attempts or sign-ins. A change made directly on disk or through git has no subject and source `FileSystem`; so does every change of `forgecms.yaml`. A page published by its `publishAt` (or hidden again because the clock went back) appears as an update without a subject, written by the scheduler of the core, see [Scheduled publishing](content.md#scheduled-publishing).
- **The subject identifier is personal data.** It is a pseudonym (for example the `sub` claim), but whoever holds the identity provider's user list can link it to a person. Treat the log accordingly; [Audit log](audit.md#limits-you-should-know) describes how to erase the entries of one subject.
- **No tamper protection** beyond append only and file permissions: the contract has no way to change or delete an entry, but whoever can write to the audit directory can. There is no hash chain.
- **The audit directory is mandatory and protected.** With the default file store the host does not start without `Audit.DataDirectory` (a registered store such as the PostgreSQL one needs none); it does not start either when a configured directory lies inside the content root, the web root, the static on demand directory or a store directory, or is reached through a symbolic link. No route serves it, the export and static on demand refuse it, and on Unix directory and files are owner only. Keep it out of backups and shares that other people read.
- **A failed write never fails a change.** The error log holds the non-sensitive fields and the diagnostic `AuditWriteFailed` shows it in the admin.
- **Nothing is deleted** unless you set `Audit.RetentionMonths`; then only whole month files. The PostgreSQL store deletes only with its own retention or a deliberate erasure by the table owner, see [PostgreSQL stores](../src/NetEvolve.ForgeCMS.PostgreSql/README.md#retention).

## Compression and caching

- Responses are compressed (Brotli or gzip) only for the page endpoint (documents included, see [Documents](documents.md)) and for static asset endpoints. Admin pages and every other dynamic response are never compressed, to avoid BREACH-style attacks on pages that carry tokens.
- Also never compressed: responses with `Set-Cookie`, with an existing `Content-Encoding`, with `no-store`, with a status other than 200, requests with an `Authorization` header, and requests of authenticated users (the draft preview included).
- Compressed responses carry `Vary: Accept-Encoding` and a weak `ETag`.
- Pages and assets are revalidated on every request by default (`max-age=0, must-revalidate`). Raise `ClientCacheMaxAge` and `AssetCacheMaxAge` only when stale pages for that long are acceptable.

## Static on demand writes and deletes files

[Static on demand](static-on-demand.md) is off by default. When you switch it on, ForgeCMS writes and deletes files in the directory you name, so treat that directory like a data directory:

- The host refuses to start when the directory lies inside the content root, the web root, the application directory or a protected directory of a store, when it is or is reached through a symbolic link, or when it is neither empty nor marked with the ForgeCMS marker file. Pick a dedicated directory.
- Only files below `pages/` are ever deleted, and only after a check that all of them are what the feature writes. A foreign file, a link or an unknown entry stops the start without deleting anything.
- File names come from the address the route index confirms, never from the request path. Drafts, previews, signed-in requests, responses with cookies, errors and redirects are never stored. The feature is off in `Development`.
- Do not serve the directory with a web server yourself and do not share it between hosts: the ForgeCMS endpoint is the only reader, and it answers with the security headers of a rendered page.

## Reverse proxies and hosting

- Terminate HTTPS in front of or in the host and send HSTS only where you intend to; ForgeCMS sends it on HTTPS requests outside `Development`.
- `/_forgecms/*` is reserved. In `Development` the hot reload stream and script live there; elsewhere those addresses answer `404`.
- Reserve your own prefixes (for example `/api`) in `ForgeCmsOptions.ReservedPrefixes` so the page endpoint never renders them. A health endpoint such as the sample's `/health` is mapped in `Development` only; decide on health endpoints in production yourself.
