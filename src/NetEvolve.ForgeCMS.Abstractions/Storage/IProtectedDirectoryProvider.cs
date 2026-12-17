namespace NetEvolve.ForgeCMS.Abstractions.Storage;

/// <summary>
/// Announces directories that no other component may ever write to (for example the content root of a store), so
/// a writer such as the static export can refuse them without referencing a store.
/// </summary>
/// <remarks>
/// <para>
/// Several providers can be registered; the protected set is the union of all of them. A store that has no such
/// directory still registers a provider that returns none. A consumer treats "no provider registered" as an
/// error and refuses to write (fail closed), because a missing provider cannot be told apart from a store that
/// forgot to announce its directory.
/// </para>
/// <para>
/// Every returned path is absolute and fully resolved (symbolic links followed, no trailing separator). The
/// paths are for refusal checks only; they must not be shown to site visitors.
/// </para>
/// </remarks>
public interface IProtectedDirectoryProvider
{
    /// <summary>Gets the absolute, fully resolved directories that must never be written to.</summary>
    /// <returns>The directories; empty when the store has none. Never <see langword="null"/>.</returns>
    IReadOnlyCollection<string> GetProtectedDirectories();
}
