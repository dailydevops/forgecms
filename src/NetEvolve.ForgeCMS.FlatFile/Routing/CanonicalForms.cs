namespace NetEvolve.ForgeCMS.FlatFile.Routing;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// The canonical form of an address: everything that is a folder (a page from an <c>index.md</c>, every overview)
/// ends with a slash, a page from a single file and a page-local file do not. The route table is first built from
/// addresses without a trailing slash, so collisions are decided per URL whatever its form; this class then turns the
/// table into the served one and adds the other form of every address as a redirect.
/// </summary>
internal static class CanonicalForms
{
    /// <summary>Gets the address with one trailing slash; the root stays <c>/</c>.</summary>
    internal static string Slash(string address) => address == "/" ? address : address + "/";

    /// <summary>Gets the canonical address of a page file; the file decides the form, not the address.</summary>
    internal static string OfPage(string file, string address) =>
        file.EndsWith("/index.md", StringComparison.Ordinal) ? Slash(address) : address;

    /// <summary>Turns a table keyed by addresses without a trailing slash into the table that is served.</summary>
    /// <param name="plain">The table keyed by addresses without a trailing slash.</param>
    /// <param name="neutralOf">Gets the language-neutral file path of a page, so that <c>index.de.md</c> is an <c>index.md</c> page.</param>
    internal static Dictionary<string, RouteResolution> Routes(
        Dictionary<string, RouteResolution> plain,
        Func<string, string> neutralOf
    )
    {
        string Form(string address) =>
            plain.GetValueOrDefault(address) switch
            {
                PageRoute page => OfPage(neutralOf(page.Path.Value), address),
                SectionOverviewRoute => Slash(address),
                _ => address,
            };

        var routes = new Dictionary<string, RouteResolution>(StringComparer.Ordinal);
        foreach (var (address, resolution) in plain)
        {
            // A redirect names the canonical form of its target, so that following it is always the last step.
            var served = resolution is RouteRedirect redirect
                ? new RouteRedirect(Form(redirect.Target), redirect.IsDraft)
                : resolution;
            var canonical = resolution is RouteRedirect ? address : Form(address);
            routes[canonical] = served;
            if (address == "/" || resolution is PageAssetRoute)
            {
                continue;
            }

            // The other form of the address: a redirect to the canonical one, or to the target of a redirect.
            var other = canonical == address ? Slash(address) : address;
            routes[other] = served is RouteRedirect ? served : new RouteRedirect(canonical, IsDraft(resolution));
        }

        return routes;
    }

    private static bool IsDraft(RouteResolution resolution) => resolution is PageRoute { IsDraft: true };
}
