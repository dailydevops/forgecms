namespace NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>
/// Runtime access to the effective values of one typed settings section, for plugins that render per request. The values saved
/// through <see cref="ISiteSettings.SaveAsync(string, IReadOnlyDictionary{string, string}, CancellationToken)"/> apply
/// without a restart. Unlike <see cref="ISiteSettings.GetAsync{T}"/> it never
/// throws for stored data: an unset or invalid section yields the defaults (and an invalid one is logged).
/// </summary>
/// <remarks>
/// Precedence: the stored (or configured) values override the defaults, key by key; the defaults are the instance of
/// <typeparamref name="T"/> registered in the service collection by host code (for example the options given to a plugin's <c>Add...</c> method),
/// otherwise a new <typeparamref name="T"/>. The returned instance is shared and cached briefly; treat it as read-only.
/// </remarks>
/// <typeparam name="T">The type registered with <c>AddSiteSettings</c>.</typeparam>
public interface ISiteSettings<T>
    where T : class
{
    /// <summary>Gets the effective settings.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings; never <see langword="null"/>.</returns>
    ValueTask<T> GetAsync(CancellationToken cancellationToken = default);
}
