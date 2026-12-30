namespace NetEvolve.ForgeCMS.PostgreSql.Content;

/// <summary>Options of <see cref="PostgreSqlContentStore"/>.</summary>
public sealed class PostgreSqlContentOptions
{
    /// <summary>Gets the collections with a <c>{slug}</c> URL pattern; all others use the <c>{path}</c> folder rules.</summary>
    public ICollection<string> SlugCollections { get; init; } = [];
}
