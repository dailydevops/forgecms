# NetEvolve.ForgeCMS.Assets.AzureBlob

Azure Blob Storage asset store for ForgeCMS: binary data in blobs, metadata in PostgreSQL.

```csharp
await AzureBlobAssetSchema.EnsureAsync(dataSource, ct); // creates the asset_blob table
IAssetStore store = new AzureBlobAssetStore(containerClient, dataSource);
```

The host owns the credentials: it builds the `BlobContainerClient` and the `NpgsqlDataSource` from its configuration.
