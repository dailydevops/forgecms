namespace NetEvolve.ForgeCMS.Telemetry;

using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Search;

/// <summary>Turns a finished search index build into a span with a back-dated start (the observer has no start signal).</summary>
internal sealed class ActivitySearchIndexObserver(ForgeCmsActivities activities) : ISearchIndexObserver
{
    public void BuildFinished(int documents, TimeSpan duration, bool succeeded)
    {
        var activity = activities.StartRoot(ForgeCmsActivities.Spans.SearchIndexBuild, duration);
        activities.Stop(
            activity,
            outcome: succeeded ? ForgeCmsMeters.Tags.Success : ForgeCmsMeters.Tags.Failure,
            error: !succeeded
        );
    }

    public void ItemsApplied(int count)
    {
        // Updates are not traced.
    }
}
