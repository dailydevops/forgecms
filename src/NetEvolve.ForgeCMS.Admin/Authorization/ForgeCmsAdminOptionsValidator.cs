namespace NetEvolve.ForgeCMS.Admin.Authorization;

using System.Globalization;
using Microsoft.Extensions.Options;

internal sealed class ForgeCmsAdminOptionsValidator : IValidateOptions<ForgeCmsAdminOptions>
{
    public ValidateOptionsResult Validate(string? name, ForgeCmsAdminOptions options)
    {
        var failures = new List<string>();
        if (options.Policy is null)
        {
            failures.Add(
                "ForgeCmsAdminOptions.RequirePolicy must be called: the admin is fail-closed and has no default policy."
            );
        }

        if (options.RoleMappings.Count == 0)
        {
            failures.Add(
                "ForgeCmsAdminOptions.MapRoles must be called at least once: a signed-in user without a mapped role gets no access."
            );
        }

        if (
            options.SessionRevalidationInterval < ForgeCmsAdminOptions.MinSessionRevalidationInterval
            || options.SessionRevalidationInterval > ForgeCmsAdminOptions.MaxSessionRevalidationInterval
        )
        {
            failures.Add(
                $"ForgeCmsAdminOptions.SessionRevalidationInterval must be between {ForgeCmsAdminOptions.MinSessionRevalidationInterval} and {ForgeCmsAdminOptions.MaxSessionRevalidationInterval}."
            );
        }

        if (options.SupportedCultures.Count > ForgeCmsAdminOptions.MaxSupportedCultures)
        {
            failures.Add(
                $"ForgeCmsAdminOptions.SupportedCultures has {options.SupportedCultures.Count} entries; at most {ForgeCmsAdminOptions.MaxSupportedCultures} are allowed."
            );
        }

        foreach (var culture in options.SupportedCultures.Take(ForgeCmsAdminOptions.MaxSupportedCultures))
        {
            if (!IsValidCultureName(culture))
            {
                failures.Add($"ForgeCmsAdminOptions.SupportedCultures contains an invalid culture name: '{culture}'.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    // The name must be a non-empty, predefined culture name (a BCP 47 tag such as "de" or "pt-BR", letters, digits and hyphens only).
    private static bool IsValidCultureName(string? culture)
    {
        if (
            string.IsNullOrWhiteSpace(culture)
            || culture.Length > 35
            || !culture.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-')
        )
        {
            return false;
        }

        try
        {
            _ = CultureInfo.GetCultureInfo(culture, predefinedOnly: true);
            return true;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }
}
