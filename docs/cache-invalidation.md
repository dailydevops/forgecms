# Cache invalidation across instances

Several instances of one site, all on the same PostgreSQL database, each keep a local cache. `AddForgePostgreSqlCacheInvalidation()`
(package `NetEvolve.ForgeCMS.PostgreSql`) lets an instance tell the others about a change with `LISTEN`/`NOTIFY`.

## Registration

```csharp
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddForgeCms();
builder.Services.AddForgePostgreSqlCacheInvalidation();
```

The call is idempotent. It needs an `NpgsqlDataSource` and the ForgeCMS core in the same service collection.

## Behavior

- Channel: `forgecms_cache`. Events sent: content, asset and site configuration changes. Each instance ignores its own notifications and replays the others' as the local event. A replayed event has `IsReplayed` set, also the one that clears the cache after a reconnect, so each change is written to the [audit log](audit.md) only by the instance that made it. A handler of your own that records changes must skip such events.
- The notification is sent after the write succeeded. If sending fails, it is logged and the write is not failed.
- A change that publishes no event sends no notification.
- With `AddPostgreSqlSiteConfiguration`, a replayed configuration change and a reconnect first reload the `site_settings` row. `SaveAsync` of the provider publishes nothing: after it, the writing instance calls `ReloadAsync` and publishes `SiteConfigurationChanged`.
- The listener is a hosted service with one dedicated connection. After a lost connection it reconnects with a growing delay; notifications sent meanwhile are lost, so a reconnect clears the whole site cache.

## Ownership

The host registers the `NpgsqlDataSource` and owns its connection string and lifetime; the feature never creates connections of its own configuration. The
registration belongs in a host that runs on the PostgreSQL stores.

## The sample host

The sample (`samples/ForgeCMS.Sample`) runs on the flat-file store and is a single instance, so it does not call the registration. The AppHost
declares a PostgreSQL resource, but no project references it yet. Add the registration when a host is wired to PostgreSQL.
