namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>
/// The sample in Production with <c>Sample:StaticWebAssets</c> on (also the host of <c>BudgetTests</c>, so the theme assets count). The AppHost runs the project unpublished, and ASP.NET Core then serves
/// the static web assets of a theme or plugin (<c>/_content/...</c>, here the Mermaid loader and mermaid.js) only when the host loads the
/// manifest. Development would load it too, but head contributions fail there (see issue #510), so Production is used.
/// </summary>
public sealed class DiagramSite : SampleSite
{
    public DiagramSite()
        : base("Production", new Dictionary<string, string> { ["Sample__StaticWebAssets"] = "true" }) { }
}
