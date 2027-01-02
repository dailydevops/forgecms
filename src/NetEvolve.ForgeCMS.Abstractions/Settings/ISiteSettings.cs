namespace NetEvolve.ForgeCMS.Abstractions.Settings;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// Typed access to the registered settings sections. Values come from the <see cref="ISiteSettingsStore"/> when it holds the
/// section, otherwise from <c>SiteConfiguration.Sections</c>. Validation uses DataAnnotations and <c>IValidatableObject</c>.
/// </summary>
public interface ISiteSettings
{
    /// <summary>Gets the registered sections.</summary>
    IReadOnlyList<SiteSettingsRegistration> Sections { get; }

    /// <summary>Gets the current, validated settings of type <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The type registered with <c>AddSiteSettings</c>.</typeparam>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="InvalidOperationException">The type is not registered, or the stored values are invalid.</exception>
    ValueTask<T> GetAsync<T>(CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>Gets the editable fields of a section with their current values.</summary>
    /// <param name="section">The section key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The fields, or <see langword="null"/> when the section is not registered.</returns>
    ValueTask<IReadOnlyList<SettingsField>?> GetFieldsAsync(
        string section,
        CancellationToken cancellationToken = default
    );

    /// <summary>Validates the input and, only when it is valid, stores it. Keys the settings type does not know are kept.</summary>
    /// <param name="section">The section key.</param>
    /// <param name="input">The new values by field name, as text.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result; invalid input is rejected with field messages and nothing is stored.</returns>
    /// <exception cref="ArgumentException">The section is not registered.</exception>
    ValueTask<SettingsValidationResult> SaveAsync(
        string section,
        IReadOnlyDictionary<string, string?> input,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Saves like <see cref="SaveAsync(string, IReadOnlyDictionary{string, string}, CancellationToken)"/> and names the
    /// actor of the change, for example for the audit log. The caller takes <paramref name="actor"/> from the
    /// authenticated principal on the server (<see cref="ICurrentActorService"/>), never from client input, and has
    /// checked the permission: this method checks none.
    /// </summary>
    /// <param name="section">The section key.</param>
    /// <param name="input">The new values by field name, as text.</param>
    /// <param name="actor">The actor, or <see langword="null"/> when none is known.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result; invalid input is rejected with field messages and nothing is stored.</returns>
    /// <remarks>The default implementation drops the actor; an implementation that publishes the change overrides it.</remarks>
    /// <exception cref="ArgumentException">The section is not registered.</exception>
    ValueTask<SettingsValidationResult> SaveAsync(
        string section,
        IReadOnlyDictionary<string, string?> input,
        CmsActor? actor,
        CancellationToken cancellationToken = default
    ) => SaveAsync(section, input, cancellationToken);
}
