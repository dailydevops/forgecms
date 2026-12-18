namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// The result of <see cref="IContentRouteIndex.ResolveAsync"/>. A closed set: <see cref="PageRoute"/>,
/// <see cref="SectionOverviewRoute"/>, <see cref="PageAssetRoute"/>, <see cref="RouteRedirect"/>, <see cref="TermRoute"/>, <see cref="TermOverviewRoute"/> and <see cref="RouteNotFound"/>.
/// </summary>
public abstract record RouteResolution
{
    /// <summary>Initializes a new instance of the <see cref="RouteResolution"/> class; only this assembly derives from it.</summary>
    private protected RouteResolution() { }
}
