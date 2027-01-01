# NetEvolve.ForgeCMS.Assets.AzureBlob

Azure Blob Storage asset store for ForgeCMS: binary data in blobs, metadata in PostgreSQL.

```csharp
await AzureBlobAssetSchema.EnsureAsync(dataSource, ct); // creates the asset_blob table
IAssetStore store = new AzureBlobAssetStore(containerClient, dataSource);
```

The host owns the credentials: it builds the `BlobContainerClient` and the `NpgsqlDataSource` from its configuration.

## Blob lifetime

Every save writes a new blob. The replaced or deleted blob is removed after the metadata change is committed:

- Removal is best effort. A failure is logged as a warning and does not fail the save or delete; the unreferenced blob stays
  behind and can be removed by hand.
- If writing the metadata row throws (lost connection, timeout, cancellation), the change may still be committed, so the new
  blob is kept. It stays behind unreferenced if the change was not committed.
- Removal is immediate. A download of the previous version that is still running, or an `AssetHandle` obtained before the
  change, can fail; read the asset again.

## Registration

```csharp
services.AddSingleton(dataSource); // or AddPostgreSqlContentStore(connectionString), which registers one
services.AddForgeCms().AddAzureBlobAssetStore(sp => containerClient);
```

`AddAzureBlobAssetStore` registers `AzureBlobAssetStore` once as a singleton under its own type and `IAssetStore` (`TryAdd`, an existing
`IAssetStore` stays), and for migration under the name `azureblob`. The migration registry gets a factory that resolves the singleton,
so the container owns and disposes the store. Calling it twice registers the name once. The metadata table is not created implicitly:
call `AzureBlobAssetSchema.EnsureAsync` at startup.
