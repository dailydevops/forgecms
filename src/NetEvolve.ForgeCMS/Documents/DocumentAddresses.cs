namespace NetEvolve.ForgeCMS.Documents;

/// <summary>The address rules of a document.</summary>
internal static class DocumentAddresses
{
    private const int MaxLength = 200;

    /// <summary>
    /// Checks an address: it starts with <c>/</c>, has no trailing slash, every segment consists of <c>a-z</c>, <c>0-9</c>,
    /// <c>.</c>, <c>_</c> and <c>-</c> and does not start with a dot, and the last segment has the extension
    /// <c>.xml</c> or <c>.txt</c> after a non-empty name.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The reason it is invalid, or <see langword="null"/>.</returns>
    internal static string? Validate(string? address)
    {
        if (string.IsNullOrEmpty(address) || address.Length > MaxLength || address[0] != '/')
        {
            return "it must start with '/' and be at most 200 characters long";
        }

        if (address[^1] == '/')
        {
            return "it must not end with '/'";
        }

        var segments = address[1..].Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment[0] == '.' || !segment.All(IsAllowed))
            {
                return "every segment must consist of a-z, 0-9, '.', '_' and '-' and not start with '.'";
            }
        }

        var last = segments[^1];
        return last.EndsWith(".xml", StringComparison.Ordinal) || last.EndsWith(".txt", StringComparison.Ordinal)
            ? null
            : "the last segment must end with '.xml' or '.txt'";
    }

    private static bool IsAllowed(char c) => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-';
}
