namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>The outcome of one Nu HTML Checker call: errors fail the run, warnings are only reported.</summary>
internal sealed record HtmlCheckResult(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
    internal bool Passed => Errors.Count == 0;
}
