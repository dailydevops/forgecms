namespace NetEvolve.ForgeCMS.Theming;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

/// <summary>Theme registration on the ForgeCMS builder.</summary>
public static class ForgeThemeBuilderExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TTheme"/>: its slots apply before the plugins and before every <c>ReplaceTemplate</c> call, so both win
    /// regardless of call order. Exactly one theme must be registered.
    /// </summary>
    /// <typeparam name="TTheme">The theme type.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddForgeCmsTheme<TTheme>(this IForgeCmsBuilder builder)
        where TTheme : class, IForgeTheme, new()
    {
        ArgumentNullException.ThrowIfNull(builder);

        var theme = new TTheme();
        _ = builder.Services.Configure<ForgeThemeOptions>(o => o.Themes.Add(theme));
        // Its own layer: plugins and the host apply after it, whatever the order of the calls.
        _ = builder.Services.Configure<ForgeTemplateOptions>(o => o.ThemeRegistrations.Add(theme.Configure));
        return builder;
    }
}
