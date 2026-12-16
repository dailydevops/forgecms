# ForgeCMS

[![License](https://img.shields.io/github/license/dailydevops/forgecms.svg)](LICENSE)
[![Build Status](https://img.shields.io/github/actions/workflow/status/dailydevops/forgecms/cicd.yml?branch=main)](https://github.com/dailydevops/forgecms/actions)

File-based, Markdown-first content management system for ASP.NET Core, built from Razor Components (.NET 11).

## Packages

- `NetEvolve.ForgeCMS.Abstractions`: contracts and models shared by all packages
- `NetEvolve.ForgeCMS`: Markdown pipeline, routing, caching, hot reload, static export
- `NetEvolve.ForgeCMS.FlatFile`: file-based content and asset store
- `NetEvolve.ForgeCMS.Theme.Default`: default theme
- `NetEvolve.ForgeCMS.Admin`: administration UI

## Build

```bash
dotnet build ForgeCMS.slnx
dotnet test
```

Contributor and agent conventions are in [AGENTS.md](AGENTS.md); see also [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
