namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>What a migration store holds.</summary>
public enum MigrationStoreKind
{
    /// <summary>An <c>IContentStore</c>.</summary>
    Content,

    /// <summary>An <c>IAssetStore</c>.</summary>
    Assets,
}
