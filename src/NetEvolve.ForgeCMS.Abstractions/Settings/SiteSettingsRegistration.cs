namespace NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>A registered settings section (see <see cref="SiteSettingsExtensions.AddSiteSettings{T}"/>).</summary>
/// <param name="Section">The section key.</param>
/// <param name="SettingsType">The type the section is bound to.</param>
public sealed record SiteSettingsRegistration(string Section, Type SettingsType);
