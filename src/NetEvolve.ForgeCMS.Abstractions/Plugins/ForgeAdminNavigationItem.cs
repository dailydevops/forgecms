namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>An entry a plugin adds to the admin navigation.</summary>
/// <param name="Title">The visible text.</param>
/// <param name="Path">The address below the admin prefix, starting with <c>/plugins/{name}</c>.</param>
/// <param name="Order">The sort key.</param>
public sealed record ForgeAdminNavigationItem(string Title, string Path, int Order)
{
    /// <summary>Gets the right a user needs to see the entry; <see langword="null"/> means every admin user.</summary>
    public CmsRight? RequiredRight { get; init; }
}
