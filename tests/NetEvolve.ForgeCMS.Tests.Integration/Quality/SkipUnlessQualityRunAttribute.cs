namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>
/// Skips a browser-dependent Quality test unless <c>FORGECMS_QUALITY</c> is <c>1</c> (set by <c>quality.yml</c>). The main CI job has no browser and
/// cannot filter by category, so it reports these tests as skipped. This is an explicit owner exception to the no-skipping rule (issue #63).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SkipUnlessQualityRunAttribute : SkipAttribute
{
    public SkipUnlessQualityRunAttribute()
        : base("Quality run only: needs a browser; set FORGECMS_QUALITY=1 (done by .github/workflows/quality.yml).") { }

    public override Task<bool> ShouldSkip(TestRegisteredContext context) =>
        Task.FromResult(Environment.GetEnvironmentVariable("FORGECMS_QUALITY") != "1");
}
