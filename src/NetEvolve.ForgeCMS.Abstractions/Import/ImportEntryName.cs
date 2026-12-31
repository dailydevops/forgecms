namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>The check an importer applies to the name of an entry inside an uploaded archive, which is client input.</summary>
public static class ImportEntryName
{
    private const int MaxLength = 400;

    /// <summary>
    /// Gets a value indicating whether <paramref name="name"/> is a plain relative file name: 1 to 400 characters, <c>/</c> as the
    /// only separator, no leading <c>/</c>, no <c>\</c>, <c>:</c> or control character and no empty, <c>.</c> or <c>..</c> segment.
    /// The name of a directory entry (ending in <c>/</c>) is not a file name. A safe name is still client input: it does not make a
    /// name usable as a file system path.
    /// </summary>
    /// <param name="name">The entry name.</param>
    /// <returns><see langword="true"/> when the name passes.</returns>
    public static bool IsSafe(string? name) =>
        name is { Length: > 0 and <= MaxLength }
        && name.IndexOfAny(['\\', ':']) < 0
        && !name.Any(char.IsControl)
        && !name.Split('/').Any(s => s is "" or "." or "..");
}
