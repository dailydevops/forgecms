# NetEvolve.ForgeCMS.PostgreSql

PostgreSQL stores for ForgeCMS (plain Npgsql, no EF Core).

## Content store

`PostgreSqlContentStore` implements `IContentStore` on an `NpgsqlDataSource`. Metadata is stored as `jsonb`, all SQL is parameterized,
and a save is a compare-and-set on a version token that changes with every save.

```csharp
await PostgreSqlSchema.MigrateAsync(dataSource, cancellationToken); // once at startup
var store = new PostgreSqlContentStore(dataSource, new PostgreSqlContentOptions { SlugCollections = ["blog"] });
```

`SlugCollections` names the collections with a `{slug}` URL pattern; the others use the `{path}` folder rules of `ContentQuery`.

## Schema

Migrations are the embedded scripts in `Schema/Migrations` (`NNNN_name.sql`), applied in order, each in a transaction, and recorded in
`schema_version`. An advisory lock serializes concurrent runs. A script holds no semicolon inside a statement.

## Site configuration

`PostgreSqlSiteConfigurationProvider` implements `ISiteConfigurationProvider` on the single `site_settings` row (migration `0002`):
a jsonb document in the shape of `forgecms.yaml` (collections, languages, consent banner, unknown sections).

```csharp
var provider = new PostgreSqlSiteConfigurationProvider(dataSource, logger);
await provider.SaveAsync(configuration, ct); // optional: write the row
await provider.LoadAsync(ct);                // at startup, throws PostgreSqlSiteConfigurationException when missing or invalid
await provider.ReloadAsync(ct);              // explicit; an invalid row is logged and the last valid configuration stays
var store = new PostgreSqlContentStore(dataSource, options, provider);
```

`Current` is synchronous and served from the in-memory snapshot. The document is mapped through plain records (the configuration
types have validating constructors and are not deserialized directly), so the constructors stay the shared validation; the rules the
YAML loader adds on top (no empty language list, `missingTranslation` needs two languages, reserved language prefixes, unique folders)
are applied too.

With a provider, the store derives `ContentItem.Language` like the file system store: from the language folder or suffix of the path in a
site with several languages, otherwise `null`.

## Metrics and audit stores

`PostgreSqlMetricsStore` (`IMetricsStore`, migration `0003`) keeps aggregated counters only: one row per day and one per day and page key.
Adds are atomic, serialized per day, saturate at `long.MaxValue`, and count keys beyond `MetricsLimits.MaxKeysPerDay` on the collective key.
It does not trim old days.

`PostgreSqlAuditStore` (`IAuditStore`, migration `0004`) appends to the `audit_entry` table; rules turn updates and deletes into no-ops.
Reads return the newest entry first.

```csharp
var metrics = new PostgreSqlMetricsStore(dataSource);
var audit = new PostgreSqlAuditStore(dataSource);
```
