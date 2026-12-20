# Testing

`dotnet test` (Microsoft.Testing.Platform, see `global.json`) runs the unit and integration tests. The main CI job (`cicd.yml`) runs everything except the category `Quality`.

## Quality runs

Tests with the TUnit category `Quality` need a browser or a container. They live in `tests/NetEvolve.ForgeCMS.Tests.Integration/Quality/` and run in their own workflow, `.github/workflows/quality.yml` (pull requests that touch `src`, `tests`, `benchmarks`, `aspire` or `samples`, and daily).

| What | Where | Rule |
| --- | --- | --- |
| Accessibility (axe-core) | `AccessibilityTests` | Tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa`; zero violations; no allow-list; best-practice rules off. Home, page, post with code block, post list, term, author, search with and without results, 404, and the admin base pages (shell, content list, editor, files, diagnostics), in light and dark at 390x844 and 1280x800. |
| HTML validation (Nu HTML Checker) | `HtmlValidationTests` | Errors fail, warnings are printed. Same pages and views. Feeds and the sitemap are not validated. |
| Budgets | `BudgetTests` | Transferred bytes per page, measured from the browser's response events on the sample site: at most 60 KB without images and at most 15 KB of JavaScript, both without `*/lib/highlightjs/*` and `mermaid*.js` (those two are excluded from both budgets). |
| Admin | `AdminChecksTests` | Under the full default Content-Security-Policy: the admin loads without a console error and attaches to its circuit (WebSocket, and long polling); the editor preview shows text and images; the reconnect display appears styled when the connection drops; a host without `UseForgeCmsSecurityHeaders()` sends `frame-ancestors 'none'`. |
| Lighthouse | `quality.yml` only | `lighthouse@13.9.1`, mobile profile, 5 runs per page, median: performance 100, accessibility 100, best practices 100, SEO 95. |
| The checkers themselves | `CheckerTests` | No browser, no container: the page weight checker fails a page with a 20 KB script, the HTML checker reads a fixed sample answer, the axe evaluator reports a known violation. |

A test never skips. Without Chromium the browser tests fail with the install command; without a pinned image the HTML tests fail with the message of the AppHost.

### Running them locally

1. Build once, then install Chromium once (it is not part of the NuGet restore):

   ```bash
   dotnet build tests/NetEvolve.ForgeCMS.Tests.Integration
   pwsh tests/NetEvolve.ForgeCMS.Tests.Integration/bin/Debug/net11.0/playwright.ps1 install chromium
   ```

2. Run the category:

   ```bash
   dotnet test --project tests/NetEvolve.ForgeCMS.Tests.Integration --treenode-filter "/*/*/*/*[Category=Quality]"
   ```

   The checker tests (`CheckerTests`) need neither browser nor container: `--treenode-filter "/*/*/CheckerTests/*"`.

3. The HTML tests start the Nu HTML Checker (`ghcr.io/validator/validator`, resource `html-checker` of `aspire/ForgeCMS.AppHost`) through the Aspire testing API; a container runtime must be running. The resource starts only on request and refuses to start while `htmlCheckerImageTag` and `htmlCheckerImageDigest` in `aspire/ForgeCMS.AppHost/Program.cs` are `UNSET`. Both values come from the owner.

The main job leaves these tests out with `--treenode-filter "/*/*/*/*[Category!=Quality]"`.
