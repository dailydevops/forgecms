namespace NetEvolve.ForgeCMS.Preview;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The index reported a draft. <paramref name="Inner"/> is what the request would get if it may preview; without the
/// permission the answer is the plain not-found page, exactly as for an unknown address.
/// </summary>
/// <param name="Inner">The decision for a permitted request: a page, a page-local file or a redirect.</param>
/// <param name="Item">
/// The content item the draft belongs to (the page itself, the page beside a file, the page a redirect leads to), or
/// <see langword="null"/> when none can be determined; then nobody may preview it.
/// </param>
/// <param name="ViaAddress">
/// For a redirect: the address it leads to. The item is then the page served there, looked up only when a preview
/// authorizer exists, so that a draft redirect costs an unauthorized request no more than an unknown address.
/// </param>
/// <param name="Otherwise">
/// What a request without the permission gets instead of the not-found page: the document at an address where a draft
/// hides nothing from the public; <see langword="null"/> everywhere else.
/// </param>
internal sealed record Draft(
    RouteDecision Inner,
    ContentPath? Item,
    string? ViaAddress = null,
    RouteDecision? Otherwise = null
) : RouteDecision
{
    /// <summary>A page-local file belongs to the <c>index.md</c> beside it; <see langword="null"/> when it has no folder.</summary>
    internal static ContentPath? PageBeside(AssetPath file)
    {
        var slash = file.Value.LastIndexOf('/', StringComparison.Ordinal);
        return slash <= 0 ? null : new ContentPath(file.Value[..slash] + "/index.md");
    }
}
