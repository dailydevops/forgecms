namespace NetEvolve.ForgeCMS.FlatFile.Content;

using NetEvolve.ForgeCMS.Abstractions.Storage;

/// <summary>
/// Announces the content root of the flat-file store as protected. It returns <see cref="PathGuard.Root"/>, the very
/// path the store reads from (same resolution: relative roots start at the application content root, a link as the
/// root is resolved once). When the root does not exist
/// or is not readable, resolving this provider throws the same <see cref="Microsoft.Extensions.Options.OptionsValidationException"/>
/// the store throws at start: a consumer gets an error, never an empty answer.
/// </summary>
internal sealed class FlatFileProtectedDirectoryProvider(PathGuard guard) : IProtectedDirectoryProvider
{
    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetProtectedDirectories() => [guard.Root];
}
