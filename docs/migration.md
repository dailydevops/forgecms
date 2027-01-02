# Migration between stores

The migration page of the admin and `IMigrationService` copy **content and assets only**. They do not copy or verify the site
configuration (`forgecms.yaml` or the `site_settings` row) or the typed settings. A report without differences says nothing about
them: move them by hand, as described here, before the host uses the target.

## Flat files to PostgreSQL

The site configuration holds every top-level section of `forgecms.yaml` that ForgeCMS does not know, and therefore the typed
settings sections too. Writing the configuration to the database moves both. Run this once, for example from a small console
application that references `NetEvolve.ForgeCMS.FlatFile` and `NetEvolve.ForgeCMS.PostgreSql`:

```csharp
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Schema;
using Npgsql;

var contentRoot = args[0];
await using var dataSource = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("FORGECMS_TARGET")!);

var loader = new SiteConfigurationLoader(contentRoot, NullLogger<SiteConfigurationLoader>.Instance);
loader.Load();

_ = await PostgreSqlSchema.MigrateAsync(dataSource, CancellationToken.None);

// SaveAsync replaces an existing row, so stop when the target already has a configuration.
await using var exists = dataSource.CreateCommand("SELECT EXISTS (SELECT 1 FROM site_settings WHERE id = 1)");
if (await exists.ExecuteScalarAsync() is true)
{
    throw new InvalidOperationException("The target already has a site configuration.");
}

var provider = new PostgreSqlSiteConfigurationProvider(dataSource);
await provider.SaveAsync(loader.Current, CancellationToken.None);
await provider.LoadAsync(CancellationToken.None); // throws when the stored row is not valid

var stored = provider.Current;
Console.WriteLine($"{stored.Title} {stored.BaseUrl}");
Console.WriteLine($"Collections: {string.Join(", ", stored.Collections.Select(c => c.Name))}");
Console.WriteLine($"Sections: {string.Join(", ", stored.Sections.Keys)}");
```

Then verify:

- Compare the printed title, address, collection names and section names with `forgecms.yaml`, and check languages and consent
  texts in the running site or in the row.
- A row in `site_settings_section` takes precedence over the section of the same name in the configuration. A target that was used
  before can have such rows; compare them (`SELECT section FROM site_settings_section`) and decide which values you want.
- Open the settings page of the admin in the new host and check the values of every section.

Register `AddPostgreSqlSiteConfiguration()` and `AddPostgreSqlSiteSettingsStore()` in the new host. Without the settings store,
settings saved in the admin are kept in memory only.

The whole of every unknown section is stored in the database as it is. If `forgecms.yaml` holds a secret in such a section, remove
it first, keep it in a secret store and change it.

## PostgreSQL to flat files

Nothing writes the core keys of `forgecms.yaml`, so this direction is manual. Keep a copy of the existing file of the target and
merge into it; do not overwrite values you want to keep.

1. Read the configuration with `SELECT settings FROM site_settings WHERE id = 1` and the typed settings with
   `SELECT section, payload FROM site_settings_section`.
2. Write `forgecms.yaml` as block YAML (do not paste the JSON; the settings store refuses a flow mapping as root):

   | Database | `forgecms.yaml` |
   | --- | --- |
   | `title`, `baseUrl`, `language`, `languages`, `missingTranslation` | the same keys under `site` |
   | `reviewRequired` | `publishing.review` |
   | `collections` | `collections` |
   | `consent` | `consent`; its `translations` become [text files](site-configuration.md#texts-per-language) |
   | every entry of `sections` | a top-level key of its own |
   | every row of `site_settings_section` | a top-level key named like `section`, replacing the entry of the same name from `sections` |

   The values are written as described in [Site configuration](site-configuration.md), which differs from the JSON for `sort` and
   `listed`.
3. Start the host on the target. An invalid file stops the start and names the line. Check the settings page of the admin.
