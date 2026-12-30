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

## Not yet implemented

- Site settings and collections in the database (`ISiteConfigurationProvider`).
- `ContentItem.Language` is not derived (the store knows no language list).
