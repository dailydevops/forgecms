namespace NetEvolve.ForgeCMS.PostgreSql.Content;

using NetEvolve.ForgeCMS.Abstractions.Storage;

/// <summary>The database store keeps nothing on disk, so it protects no directory.</summary>
internal sealed class PostgreSqlProtectedDirectoryProvider : IProtectedDirectoryProvider
{
    public IReadOnlyCollection<string> GetProtectedDirectories() => [];
}
