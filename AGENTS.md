# AGENTS.md

Single source of conventions for every contributor and coding agent. `CLAUDE.md` only points here.

## Build and test

```bash
dotnet build ForgeCMS.slnx    # must finish without warnings
dotnet test                   # Microsoft.Testing.Platform runner (see global.json)
```

SDK 11.0.x, target framework `net11.0` only. Package versions live in `Directory.Packages.props`; project files carry no versions.

## Architecture rules

- Layout: `src/` (packages), `samples/`, `aspire/`, `tests/`, `benchmarks/`.
- Every `src` project except the core (`NetEvolve.ForgeCMS`) references `NetEvolve.ForgeCMS.Abstractions` only. The core references Abstractions. The host (`samples/ForgeCMS.Sample`) composes all packages.
- Themes and plugins compile against Abstractions only.
- `AddForgeCms()` in the core calls one internal stub per feature folder (`AddForgeMarkdown`, `AddForgeTemplates`, `AddForgeTheming`, `AddForgeRouting`, `AddForgeMessaging`, `AddForgeHotReload`, `AddForgeExport`, `AddForgeSecurityHeaders`, `AddForgeMigration`). Each feature is filled only by the issue that owns its folder.
- Shared contracts in Abstractions change only through a contract issue reviewed by the owner.
- Do not edit `ForgeCMS.slnx` or `Directory.Packages.props` outside scaffold or package issues.
- Change only the folders your issue owns.

## Test obligations

- Test-first: write the test, see it fail for the expected reason, then implement.
- Test framework is TUnit. Contract suites are abstract and run against every store implementation.
- Never skip or weaken tests, analyzers or checks.
- Use synthetic data only.

## Commits and pull requests

- Conventional Commits: `<type>[scope]: <description>`; breaking changes marked with `!` or a `BREAKING CHANGE:` footer.
- Commit messages and pull request descriptions never mention AI assistance or tools, and carry no attribution trailers.
- One issue, one branch (`<type>/wp-<id>-<slug>`), one pull request containing `Closes #<issue>`.
- Never push to `main`.

## Definition of done

Acceptance criteria met; required tests added and green; `dotnet build ForgeCMS.slnx` without warnings; public API documented with XML comments; no change outside the owned folders.
