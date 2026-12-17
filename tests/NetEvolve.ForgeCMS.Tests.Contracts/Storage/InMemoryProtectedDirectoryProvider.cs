namespace NetEvolve.ForgeCMS.Tests.Contracts.Storage;

using NetEvolve.ForgeCMS.Abstractions.Storage;

/// <summary>In-memory fake of <see cref="IProtectedDirectoryProvider"/>: a store without protected directories.</summary>
public sealed class InMemoryProtectedDirectoryProvider : IProtectedDirectoryProvider
{
    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetProtectedDirectories() => [];
}
