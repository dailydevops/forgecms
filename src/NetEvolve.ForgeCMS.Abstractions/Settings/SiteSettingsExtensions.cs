namespace NetEvolve.ForgeCMS.Abstractions.Settings;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Registration of settings sections.</summary>
public static class SiteSettingsExtensions
{
    /// <summary>
    /// Registers a settings section: its values are bound to <typeparamref name="T"/> (public read-write properties of text, number,
    /// boolean and enumeration type), validated with DataAnnotations and <c>IValidatableObject</c>, and editable in the admin.
    /// </summary>
    /// <typeparam name="T">The settings type.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="section">The section key, for example <c>seo</c>.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">The section is empty or already registered for another type.</exception>
    public static IForgeCmsBuilder AddSiteSettings<T>(this IForgeCmsBuilder builder, string section)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(section);

        var registration = new SiteSettingsRegistration(section, typeof(T));
        foreach (var descriptor in builder.Services)
        {
            if (
                descriptor.ServiceType == typeof(SiteSettingsRegistration)
                && descriptor.ImplementationInstance is SiteSettingsRegistration existing
                && string.Equals(existing.Section, section, StringComparison.Ordinal)
            )
            {
                if (existing == registration)
                {
                    return builder;
                }

                throw new ArgumentException(
                    $"The section '{section}' is already registered for {existing.SettingsType.Name}.",
                    nameof(section)
                );
            }
        }

        _ = builder.Services.AddSingleton(registration);
        return builder;
    }
}
