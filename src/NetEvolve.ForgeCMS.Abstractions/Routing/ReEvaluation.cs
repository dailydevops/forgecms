namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The result of <see cref="IContentRouteIndex.ReEvaluateAsync"/>.</summary>
/// <param name="Changed">The items whose visibility changed through <c>publishAt</c> since the last evaluation; empty when none.</param>
/// <param name="NextDue">The earliest <c>publishAt</c> after the evaluated instant of a page that waits for it, or <see langword="null"/> when no page is scheduled.</param>
public sealed record ReEvaluation(IReadOnlyList<ScheduledChange> Changed, DateTimeOffset? NextDue);
