namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>An entry a plugin adds to the admin navigation.</summary>
/// <param name="Title">The visible text.</param>
/// <param name="Path">The address below the admin prefix, starting with <c>/plugins/{name}</c>.</param>
/// <param name="Order">The sort key.</param>
public sealed record ForgeAdminNavigationItem(string Title, string Path, int Order);
