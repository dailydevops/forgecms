# NetEvolve.ForgeCMS.Templates

Project templates for ForgeCMS (`dotnet new`).

```bash
dotnet new install NetEvolve.ForgeCMS.Templates
dotnet new forgecms-site -n Acme.Site
```

| Template | Short name | What it creates |
| --- | --- | --- |
| ForgeCMS site | `forgecms-site` | A small site: flat-file content, the default theme, a content type (`AddContentType`), site settings (`AddSiteSettings`), a model enricher, a contact form (`AddForm`) with texts rendered by `ForgeTexts`, and one sample post. |
| ForgeCMS theme | `forgecms-theme` | A Razor class library with components for the required and the feature slots, compiled against `NetEvolve.ForgeCMS.Abstractions` only. |
| ForgeCMS plugin | `forgecms-plugin` | A plugin with one directive and English and German visitor texts (`ForgeTexts`), compiled against `NetEvolve.ForgeCMS.Abstractions` only. |

## Parameters

- `ForgeCmsVersion`: the version of the ForgeCMS packages the generated project references. The default is the version of the template package, written into the package when it is packed (a fixed version, never a floating one). Example: `dotnet new forgecms-site -n Acme.Site --ForgeCmsVersion 1.2.3`.
- `PluginName` (`forgecms-plugin` only): the plugin name, `^[a-z][a-z0-9-]{0,31}$`. The default is `greeting`.

Use a project name of letters, digits and dots (`Acme.Site`): it becomes the namespace.

## How the package is built

The template sources live in `content/<short name>/`. They are content, not part of this project: the project compiles nothing (`EnableDefaultItems` is off). The project file of a template is stored as `*.csproj.template` and renamed by `template.json`, so that no second project file lies below `src/`. While packing, the target `StampTemplateVersion` writes the pack version as the default of `ForgeCmsVersion` into each `template.json`.

The packages the generated projects reference are not on nuget.org yet. The integration test `TemplateBuildTests` therefore packs the repository projects into a temporary feed, installs the template package into a private template hive, instantiates every template, builds it against that feed and nuget.org, and starts the site.
