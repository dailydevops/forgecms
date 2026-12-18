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
        var details = new List<AliasProblem>();
        var result = Read(value, reserved, details);
        problems.AddRange(details.Select(d => d.Message));
        return result;
    }

    /// <summary>Reads the value of one page and keeps the structured reason of every ignored value.</summary>
    /// <param name="value">The raw front matter value.</param>
    /// <param name="reserved">The reserved prefixes; <see langword="null"/> means only the fixed ones.</param>
    /// <param name="problems">Receives one entry per ignored value.</param>
    /// <returns>The valid aliases, normalized (no trailing slash), without duplicates, in the order written.</returns>
    internal static List<string> Read(object? value, ReservedPrefixSet? reserved, List<AliasProblem> problems)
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
                problems.Add(
                    new(
                        $"Value {PermalinkRules.Show(value)} is ignored: it is not a string or a list of strings",
                        "value",
                        PermalinkRules.Show(value),
                        "notStringOrList"
                    )
                );
                return result;
        }

        var count = 0;
        foreach (var item in items)
        {
            if (++count > MaxPerPage)
            {
                problems.Add(new($"Aliases beyond the first {MaxPerPage} are ignored", "limit"));
                break;
            }

            if (PermalinkRules.CheckKey(item, reserved) is { } reason)
            {
                problems.Add(
                    new(
                        $"Alias {PermalinkRules.Show(item)} is ignored: {PermalinkRules.ReasonText(reason)}",
                        "value",
                        PermalinkRules.Show(item),
                        reason
                    )
                );
            }
            else if (seen.Add(PermalinkRules.Normalize((string)item!)))
            {
                result.Add(PermalinkRules.Normalize((string)item!));
            }
        }

        return result;
    }
}

/// <summary>One ignored alias value: the English text and its parts (<c>Kind</c> <c>value</c> or <c>limit</c>).</summary>
/// <param name="Message">The English text without the file.</param>
/// <param name="Kind">The kind of the problem.</param>
/// <param name="Value">The shown value, for kind <c>value</c>.</param>
/// <param name="Reason">The reason key, for kind <c>value</c>.</param>
internal sealed record AliasProblem(string Message, string Kind, string? Value = null, string? Reason = null);
