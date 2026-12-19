namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// Marks an admin page of a plugin as needing one right. For a user without it the address answers exactly like an unknown admin address
/// (a direct request, and a navigation inside an open admin session), and nothing of the page renders. The right belongs to the page, not to
/// the plugin prefix; a page without this attribute is open to every admin user. The page should state the same right on its navigation item.
/// </summary>
/// <param name="right">The right the user needs.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class RequiresAdminRightAttribute(CmsRight right) : Attribute
{
    /// <summary>Gets the right the user needs.</summary>
    public CmsRight Right { get; } = right;
}
