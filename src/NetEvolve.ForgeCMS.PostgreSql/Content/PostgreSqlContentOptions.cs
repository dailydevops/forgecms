namespace NetEvolve.ForgeCMS.PostgreSql.Content;

/// <summary>Options of <see cref="PostgreSqlContentStore"/>.</summary>
public sealed class PostgreSqlContentOptions
{
    /// <summary>Gets the collections with a <c>{slug}</c> URL pattern; all others use the <c>{path}</c> folder rules.</summary>
    public ICollection<string> SlugCollections { get; init; } = [];

    /// <summary>Gets the number of revisions kept per item, the current state included; at least 1.</summary>
    public int MaxRevisions { get; init; } = 20;
}
