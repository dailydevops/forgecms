namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// Reads the <c>aliases</c> front matter value. An alias has the form of a permalink, so the permalink rules are used
/// unchanged; see <c>IContentRouteIndex</c>.
/// </summary>
internal static class AliasRules
{
    /// <summary>The most aliases of one page that are used.</summary>
    internal const int MaxPerPage = 32;

    /// <summary>The most aliases of the whole site that are used.</summary>
    internal const int MaxTotal = 10_000;

    /// <summary>Reads the value of one page.</summary>
    /// <param name="value">The raw front matter value.</param>
    /// <param name="reserved">The reserved prefixes; <see langword="null"/> means only the fixed ones.</param>
    /// <param name="problems">Receives one message per ignored value, naming the value.</param>
    /// <returns>The valid aliases, normalized (no trailing slash), without duplicates, in the order written.</returns>
    internal static List<string> Read(object? value, ReservedPrefixSet? reserved, List<string> problems)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<object?> items;
        switch (value)
        {
            case string:
                items = [value];
                break;
            case IEnumerable<object?> list:
                items = list;
                break;
            default:
                problems.Add($"Value {PermalinkRules.Show(value)} is ignored: it is not a string or a list of strings");
                return result;
        }

        var count = 0;
        foreach (var item in items)
        {
            if (++count > MaxPerPage)
            {
                problems.Add($"Aliases beyond the first {MaxPerPage} are ignored");
                break;
            }

            if (PermalinkRules.Check(item, reserved) is { } reason)
            {
                problems.Add($"Alias {PermalinkRules.Show(item)} is ignored: {reason}");
            }
            else if (seen.Add(PermalinkRules.Normalize((string)item!)))
            {
                result.Add(PermalinkRules.Normalize((string)item!));
            }
        }

        return result;
    }
}
