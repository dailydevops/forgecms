namespace NetEvolve.ForgeCMS.Theming;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

internal static class ForgeCmsThemingServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeTheming(this IServiceCollection services)
    {
        _ = services.AddOptions<ForgeThemeOptions>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<ForgeThemeOptions>, SingleThemeValidator>();
        return services;
    }

    private sealed class SingleThemeValidator : IValidateOptions<ForgeThemeOptions>
    {
        public ValidateOptionsResult Validate(string? name, ForgeThemeOptions options) =>
            options.Themes.Count switch
            {
                1 => ValidateOptionsResult.Success,
                0 => ValidateOptionsResult.Fail("There is no theme registered; call AddForgeCmsTheme<TTheme>()."),
                _ => ValidateOptionsResult.Fail("Exactly one theme is allowed, but more than one theme is registered."),
            };
    }
}
