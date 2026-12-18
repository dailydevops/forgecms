namespace NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;

/// <summary>
/// The contract table of <c>docs/diagnostics.md</c> ("Arguments of the codes"): which named values each code (and
/// kind) carries and the stable reason keys. Tests read the documentation, so that code, resources and documentation
/// cannot drift apart.
/// </summary>
public static class DiagnosticsDocTable
{
    private static string Document()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllText(
            Path.Combine(
                dir?.FullName ?? throw new InvalidOperationException("Repository root not found."),
                "docs",
                "diagnostics.md"
            )
        );
    }

    private static IEnumerable<string[]> TableRows(string heading)
    {
        var lines = Document().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var start = lines.FindIndex(l => l.StartsWith("## Arguments of the codes", StringComparison.Ordinal));
        var section = lines.Skip(start + 1).TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal)).ToList();
        var at = section.FindIndex(l => l.StartsWith(heading, StringComparison.Ordinal));
        return section
            .Skip(at)
            .Skip(2)
            .TakeWhile(l => l is ['|', ..])
            .Select(l => l.Trim('|').Split('|').Select(c => c.Trim().Trim('`')).ToArray());
    }

    /// <summary>Gets the rows of the table of the codes.</summary>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<DiagnosticsDocRow> Rows() =>
        [
            .. TableRows("| Code")
                .Select(c => new DiagnosticsDocRow(
                    c[0],
                    c[1].Length == 0 ? null : c[1],
                    [.. c[2].Split(',').Select(a => a.Trim().Trim('`')).Where(a => a.Length > 0)]
                )),
        ];

    /// <summary>Gets the reason keys of the second table.</summary>
    /// <returns>The keys.</returns>
    public static IReadOnlyList<string> Reasons()
    {
        var lines = Document().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var at = lines.FindIndex(l => l.StartsWith("| Key | Meaning", StringComparison.Ordinal));
        return
        [
            .. lines
                .Skip(at + 2)
                .TakeWhile(l => l is ['|', ..])
                .Select(l => l.Trim('|').Split('|')[0].Trim().Trim('`')),
        ];
    }
}
