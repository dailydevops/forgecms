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

## Revisions

The same class implements `IContentRevisionStore` (migration `0006`). Every successful save records the saved state in `content_revision`
and prunes the oldest beyond `PostgreSqlContentOptions.MaxRevisions` (default 20, values below 1 are rejected by the constructor), in the
same transaction as the save; a delete removes the revisions with the item. `AddPostgreSqlContentStore` registers the one instance under
both interfaces, so the admin shows the history and restore. When another content store is already registered, neither interface is
taken, and PostgreSQL is only a migration target.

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
It keeps everything unless you give it a retention (see below).

`PostgreSqlAuditStore` (`IAuditStore`, migration `0004`) appends to the `audit_entry` table; rules turn updates and deletes into no-ops
(migration `0008` opens deletes for retention and erasure only). Reads return the newest entry first.

```csharp
var metrics = new PostgreSqlMetricsStore(dataSource, retentionMonths: 24); // 1 to 120, default: keep everything
var audit = new PostgreSqlAuditStore(dataSource, retentionMonths: 24);     // 1 to 1200, default: keep everything
// In a host, register them instead (see "Registration") and apply the retention at startup:
await PostgreSqlSchema.MigrateAsync(dataSource, cancellationToken);
await app.Services.GetRequiredService<PostgreSqlMetricsStore>().ApplyRetentionAsync(cancellationToken);
await app.Services.GetRequiredService<PostgreSqlAuditStore>().ApplyRetentionAsync(cancellationToken);
```

### Retention

`ForgeCmsOptions.Metrics.RetentionMonths` and `ForgeCmsOptions.Audit.RetentionMonths` do not reach these stores (the core logs a
warning when they are set); pass the number to the constructor. As with the file stores, everything older than the current month
(UTC) minus this number is deleted: with `2`, in May, all before 1 March. `ApplyRetentionAsync` deletes at once and reports a
failure; the first write of each month deletes too, logs a failure as a warning (pass a `logger`) and tries again with the next
write. The audit month is that of the entry time (`ts`), the file store uses the time of writing. Without a number nothing is deleted.

The audit retention only works when the connection uses the role that owns `audit_entry` (the one that ran the migration).

### Erasing audit entries

A plain `DELETE` changes nothing. To erase the entries of one subject, run as the table owner:

```sql
BEGIN;
SET LOCAL forgecms.audit_delete = 'on';
DELETE FROM audit_entry WHERE subject_id = 'the-subject-id';
COMMIT;
```

## Search index

`PostgreSqlSearchIndex` implements `ISearchIndex` on the `search_document` table (migration `0005`). The words are produced in .NET by the
rules of the contract and written as the lexemes of one weighted `tsvector` column (title A, tags B, body C) on every write; queries are
prefix `tsquery` values answered through a GIN index, scored 4/2/1 per term and field. No language-specific text search configuration
(stemming, stop words) is used, so matching is identical to the in-memory index. A `tsvector` holds at most 1 MiB: for a document of extreme size
only the first distinct words (title, tags, then body) are indexed.

```csharp
await PostgreSqlSchema.MigrateAsync(dataSource, cancellationToken);
ISearchIndex index = new PostgreSqlSearchIndex(dataSource);
```

## Registration

```csharp
services.AddForgeCms().AddPostgreSqlContentStore(connectionString, o => o.SlugCollections.Add("blog"));
// or with an NpgsqlDataSource you registered yourself:
services.AddSingleton(dataSource);
services.AddForgeCms().AddPostgreSqlContentStore(o => o.SlugCollections.Add("blog"));
```

`AddPostgreSqlContentStore` registers `PostgreSqlContentStore` once as a singleton under its own type and `IContentStore` (`TryAdd`, an
existing `IContentStore` stays), and for migration under the name `postgresql`. The migration registry never disposes what a factory
creates, so the factory resolves the container singleton and the container owns the store; with a connection string the container also
owns the `NpgsqlDataSource` (an already registered one is kept). Calling it twice registers the name once. The database is not migrated
implicitly: call `PostgreSqlSchema.MigrateAsync` at startup.

The other services are registered one by one. Each call replaces the default of the core (the last call wins):

```csharp
services.AddForgeCms()
    .AddPostgreSqlContentStore(connectionString)   // IContentStore, IContentRevisionStore, migration store
    .AddPostgreSqlSiteConfiguration()              // ISiteConfigurationProvider, loaded when the host starts
    .AddPostgreSqlSiteSettingsStore()              // ISiteSettingsStore
    .AddPostgreSqlSearchIndex()                    // ISearchIndex
    .AddPostgreSqlAuditStore(retentionMonths: 24)  // IAuditStore; no Audit.DataDirectory needed
    .AddPostgreSqlMetricsStore(retentionMonths: 24); // IMetricsStore
```

The site configuration row must exist before the host starts (write it once with `PostgreSqlSiteConfigurationProvider.SaveAsync`),
otherwise the start fails.

### Page routing

`AddPostgreSqlContentStore` also registers the `IContentRouteIndex` over the database (`TryAdd`, only together with its own
`IContentStore`), so a host needs no flat-file store to serve pages. The routing rules are the ones of the flat-file store
(they live in Abstractions). It needs an `ISiteConfigurationProvider` and a migrated database:

- The route table is built in memory when the host starts; a database that cannot be read fails the start. A host that is
  built but never started (such as a static export) gets an `InvalidOperationException` from the index.
- The commands refresh it after every save and delete; an asset or configuration change and, with
  `AddForgePostgreSqlCacheInvalidation`, a content change of another instance refresh it too. A direct call of the store
  needs `IContentRouteIndex.RefreshAsync`.
- A refresh reads every content row (the body only of `_index.md`) and lists all assets.
- Page-local files are the files of a registered `IAssetStore` below the collection folders; without one there are none.
- The store keeps no `id`, `title`, `date`, `order`, `draft` or `owner` in the metadata; these have their own columns. So
  a page below a cascaded `draft: true` cannot be published by saving it through the store.
- The route index reports a warning for every file with an ignored `permalink`, alias or `publishAt`, and for every file
  the page lookup leaves out or finds contradictory, in the content diagnostics and in the log.

Do not combine `AddFlatFileStore` with `AddPostgreSqlSiteConfiguration`: the flat-file stores read the configuration when
they are created, which is before the row is loaded, so the start fails.

## Cache invalidation across instances

`AddForgePostgreSqlCacheInvalidation()` makes every instance of a site clear its local cache when another instance changes content, an
asset or the site configuration. Each change is sent with `pg_notify` on the channel `forgecms_cache` and replayed on the other instances
as the local event (`ContentChanged`, `AssetChanged`, `SiteConfigurationChanged`).

```csharp
builder.Services.AddNpgsqlDataSource(connectionString); // the host owns the data source
builder.Services.AddForgeCms();
builder.Services.AddForgePostgreSqlCacheInvalidation();
```

- The registration is idempotent and needs an `NpgsqlDataSource` plus the ForgeCMS core in the same service collection. The host owns the data source and its connection string.
- The listener is a hosted service that holds one dedicated connection (`LISTEN`); it is opened in `StartAsync`.
- After a lost connection the listener reconnects with a growing delay (250 ms up to 30 s). Notifications sent meanwhile are lost, so a reconnect clears the whole site cache.
- With `AddPostgreSqlSiteConfiguration`, a replayed configuration change and a reconnect first reload the `site_settings` row. `SaveAsync` of the provider publishes nothing: after it, the writing instance calls `ReloadAsync` and publishes `SiteConfigurationChanged`.
- A `site_settings` row changed between its load and `LISTEN` is replayed once while the listener starts.
- A change that publishes no event sends no notification. A failed notification is logged and never fails the write.
- The sample host uses the flat-file store and does not register this feature; see [Cache invalidation](../../docs/cache-invalidation.md).

## Site settings store

`PostgreSqlSiteSettingsStore` implements `ISiteSettingsStore` (typed site settings) on the table `site_settings_section` (migration
`0007`): one row per section with the section key and a jsonb object.

```csharp
services.AddSingleton(dataSource);
services.AddForgeCms().AddPostgreSqlSiteSettingsStore(); // replaces the default in-memory store
```

- `ReadAsync` returns the section's values, or `null` when nothing was stored for it. Numbers read back as `long` or `double`, arrays as `List<object?>`, objects as dictionaries.
- `WriteAsync` replaces the whole section in one `INSERT ... ON CONFLICT DO UPDATE` statement; concurrent writers end with the last writer's complete values and other sections are never touched.
- A section key must be non-empty and at most 200 characters (`ArgumentException` otherwise); it is always passed as a parameter.
- The sections are separate from the `site_settings` row of the site configuration (`PostgreSqlSiteConfigurationProvider`), so saving settings does not need a configuration reload.
