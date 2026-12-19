namespace NetEvolve.ForgeCMS.Search;

/// <summary>The address rules of the search page (the rules of the documents, without the file extension).</summary>
internal static class SearchAddresses
{
    private const int MaxLength = 200;

    /// <summary>Checks an address and gives the reason it is invalid, or <see langword="null"/>.</summary>
    internal static string? Validate(string? address)
    {
        if (string.IsNullOrEmpty(address) || address.Length > MaxLength || address[0] != '/')
        {
            return "it must start with '/' and be at most 200 characters long";
        }

        if (address[^1] == '/')
        {
            return "it must not end with '/' and must not be the root";
        }

        foreach (var segment in address[1..].Split('/'))
        {
            if (segment.Length == 0 || segment[0] == '.' || !segment.All(IsAllowed))
            {
                return "every segment must consist of a-z, 0-9, '.', '_' and '-' and not start with '.'";
            }
        }

        return null;
    }

    private static bool IsAllowed(char c) => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-';
}
