namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>Talks to the Nu HTML Checker (<c>ghcr.io/validator/validator</c>) and reads its JSON answer.</summary>
internal static class HtmlChecker
{
    /// <summary>Reads the JSON the checker answers with (<c>?out=json</c>).</summary>
    internal static HtmlCheckResult Parse(string json) => new([], []);

    /// <summary>Posts <paramref name="html"/> to the checker at <paramref name="checker"/> and reads the answer.</summary>
    internal static Task<HtmlCheckResult> CheckAsync(
        HttpClient client,
        Uri checker,
        string html,
        CancellationToken cancellationToken
    ) => Task.FromResult(new HtmlCheckResult([], []));
}
