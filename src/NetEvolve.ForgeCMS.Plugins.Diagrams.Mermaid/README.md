# NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid

Renders ` ```mermaid ` code blocks as diagrams in the browser with [Mermaid](https://mermaid.js.org).

```csharp
builder.AddMermaid();
```

- **Loading.** The plugin adds one small same-origin script to the page head. mermaid.js (a local static web asset of the plugin) is
  requested only when the page contains a `mermaid` code block; pages without one request nothing else.
- **Without JavaScript** or for a diagram that does not parse, the code block with the source stays visible.
- **Light and dark.** The diagram follows `data-theme` of the page (the default theme toggle) and `prefers-color-scheme`, and renders
  again when either changes.
- **Strict mode.** Mermaid runs with `securityLevel: "strict"`. The default Content Security Policy (`style-src 'self'`) is kept: the
  SVG styles are applied through the CSSOM (`adoptedStyleSheets`, `element.style`), also the style of the root `<svg>`,
  which holds the colors. Verified in Chromium (Playwright, the sample page
  `/docs/diagrams/`, default CSP, no `BypassCSP`): the SVG renders. The repository's Chromium (Playwright 1.66.1) logs no
  console problem; Chromium 156 (Playwright 1.64.1) logs one "Applying inline style violates" error per Mermaid render (one on load,
  one more per theme change). The diagram is not affected.
  The sample host needs
  `Sample:StaticWebAssets=true` when run unpublished outside Development (see `samples/ForgeCMS.Sample/Program.cs`).
- The texts of the plugin are none: it shows no text of its own.

## Data flow

Nothing leaves the site. No cookie, no storage, no third-party request. The plugin adds no Content Security Policy source.

## Bundled third-party file

`wwwroot/lib/mermaid/mermaid.min.js` is mermaid 13.0.0, unchanged from the npm package tarball, with its `LICENSE` (MIT) and
`THIRD_PARTY_NOTICES`. Version, size and SHA-256 are in `wwwroot/lib/mermaid/ORIGIN.md`; a unit test checks the hash. The file is
about 2.6 MB and is excluded from the page weight budgets like `highlight.js`.

## Updating the vendored mermaid file

The file changes only through a deliberate pull request that updates the pinned SHA-256 and size in `MermaidAssetTests` and in
`wwwroot/lib/mermaid/ORIGIN.md` together with the file (and `LICENSE` / `THIRD_PARTY_NOTICES` if they changed). Review the upstream
changelog in the pull request. How to:

```bash
npm pack mermaid@<version>            # downloads mermaid-<version>.tgz
tar -xzf mermaid-<version>.tgz        # unpack into a fresh, empty directory
cp package/dist/mermaid.min.js src/NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid/wwwroot/lib/mermaid/
sha256sum package/dist/mermaid.min.js && wc -c < package/dist/mermaid.min.js   # new hash and size
```

Then enter the version, hash and size in the test and in `ORIGIN.md`, run the Mermaid unit tests and verify the diagram page in a browser.

## Known limitations

- Only Chromium is checked automatically. Firefox 157 and WebKit 27.2 (Playwright builds) were checked by hand on the sample page
  `/docs/diagrams/` under the default CSP: the diagram renders with its colors and follows the theme toggle. WebKit logs one
  "Refused to apply a stylesheet" console error; the diagram is not affected. For the Chromium console messages see "Strict mode" above.
