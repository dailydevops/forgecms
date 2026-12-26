namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Deque.AxeCore.Commons;

/// <summary>Turns an axe result into failures: every violation is one, there is no allow-list.</summary>
internal static class AxeEvaluator
{
    /// <summary>The axe rule tags that count; best-practice rules are off.</summary>
    internal static readonly string[] Tags = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];

    /// <summary>Returns one text per violation; an empty list means the page is clean.</summary>
    internal static IReadOnlyList<string> Evaluate(string page, AxeResult result) =>
        [
            .. result.Violations.Select(v =>
                $"{page}: {v.Id} ({v.Impact}) {v.Help}: "
                + string.Join("; ", v.Nodes.Select(static n => string.Join(' ', n.Target.ToString())))
            ),
        ];
}
