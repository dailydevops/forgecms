# Testing

`dotnet test` (Microsoft.Testing.Platform, see `global.json`) runs the unit and integration tests. The main CI job (`cicd.yml`) runs everything; the browser-based `Quality` tests skip themselves there (see below).

## Quality runs

Tests with the TUnit category `Quality` need a browser or a container. They live in `tests/NetEvolve.ForgeCMS.Tests.Integration/Quality/` and run in their own workflow, `.github/workflows/quality.yml` (pull requests that touch `src`, `tests`, `benchmarks`, `aspire` or `samples`, and daily).

| What | Where | Rule |
| --- | --- | --- |
| Accessibility (axe-core) | `AccessibilityTests` | Tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa`; zero violations; no allow-list; best-practice rules off. Home, page, post with code block, post list, term, author, search with and without results, 404, and the admin base pages (shell, content list, editor, files, diagnostics), in light and dark at 390x844 and 1280x800. |
| HTML validation (Nu HTML Checker) | `HtmlValidationTests` | Errors fail, warnings are printed. Same pages and views. Feeds and the sitemap are not validated. |
| Budgets | `BudgetTests` | Transferred bytes per page, measured from the browser's response events on the sample site: at most 60 KB without images and at most 15 KB of JavaScript, both without `*/lib/highlightjs/*` and `mermaid*.js` (those two are excluded from both budgets). The budget host serves the static web assets (`Sample:StaticWebAssets`, as the diagram tests do), so the theme assets under `/_content/` count and the test asserts a 200 for at least one. |
| Admin | `AdminChecksTests` | Under the full default Content-Security-Policy: the admin loads without a console error and attaches to its circuit (WebSocket, and long polling); the editor preview shows text and images; the reconnect display appears styled when the connection drops; a host without `UseForgeCmsSecurityHeaders()` sends `frame-ancestors 'none'`. |
| Lighthouse | `quality.yml` only | `lighthouse@13.9.1`, mobile profile, 5 runs per page, median: performance 100, accessibility 100, best practices 100, SEO 95. |
| The checkers themselves | `CheckerTests` | No browser, no container: the page weight checker fails a page with a 20 KB script, the HTML checker reads a fixed sample answer, the axe evaluator reports a known violation. |

The browser tests (`AccessibilityTests`, `HtmlValidationTests`, `BudgetTests`, `AdminChecksTests`) skip themselves unless the environment variable `FORGECMS_QUALITY` is `1`, because the shared pipeline of the main job has no test filter and no browser. This is an explicit owner exception to the rule against skipping tests (issue #63); `quality.yml` sets the variable and fails if any test was skipped. With the variable set, a missing Chromium fails the tests with the install command. The checker self-tests (`CheckerTests`) never skip.

### Running them locally

1. Build once, then install Chromium once (it is not part of the NuGet restore):

   ```bash
   dotnet build tests/NetEvolve.ForgeCMS.Tests.Integration
   pwsh tests/NetEvolve.ForgeCMS.Tests.Integration/bin/Debug/net11.0/playwright.ps1 install chromium
   ```

2. Run the category:

   ```bash
   FORGECMS_QUALITY=1 dotnet test --project tests/NetEvolve.ForgeCMS.Tests.Integration --treenode-filter "/*/*/*/*[Category=Quality]"
   ```

   The checker tests (`CheckerTests`) need neither browser nor container: `--treenode-filter "/*/*/CheckerTests/*"`.

3. The HTML tests start the Nu HTML Checker (`ghcr.io/validator/validator`, resource `html-checker` of `aspire/ForgeCMS.AppHost`) through the Aspire testing API; a container runtime must be running. The resource starts only on request; the image is pinned (tag `latest` and digest) by `htmlCheckerImageTag` and `htmlCheckerImageDigest` in `aspire/ForgeCMS.AppHost/Program.cs`, and refuses to start if either is reset to `UNSET`.

Run locally, set `FORGECMS_QUALITY=1` first.
