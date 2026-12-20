namespace NetEvolve.ForgeCMS.Metrics;

using NetEvolve.ForgeCMS.Search;

/// <summary>Feeds the search index figures of the indexer into the meter of the core.</summary>
internal sealed class MeterSearchIndexObserver(ForgeCmsMeters meters) : ISearchIndexObserver
{
    public void BuildFinished(int documents, TimeSpan duration, bool succeeded) =>
        meters.SearchBuild(duration, succeeded);

    public void ItemsApplied(int count) => meters.SearchUpdates(count);
}
