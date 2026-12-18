namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Plugin registration on the ForgeCMS builder. Lives in Abstractions so a plugin package needs no other reference.</summary>
public static class ForgeCmsBuilderPluginExtensions
{
    /// <summary>
    /// Adds <typeparamref name="TPlugin"/>: its <see cref="IForgePlugin.Configure"/> runs now and its contributions are validated now.
    /// The order of <c>AddXyz()</c> calls is irrelevant: at start the core applies the layers core defaults, theme, plugins (by name), host,
    /// the later layer winning. Host registrations (<c>ReplaceTemplate</c>, <c>AddDirective</c>) therefore always win over plugins.
    /// Conflicts between plugins stop the start. Adding the same plugin type twice has no further effect.
    /// </summary>
    /// <typeparam name="TPlugin">The plugin type.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">The plugin name or a contribution is invalid.</exception>
    public static IForgeCmsBuilder AddForgeCmsPlugin<TPlugin>(this IForgeCmsBuilder builder)
        where TPlugin : class, IForgePlugin, new()
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (
            builder.Services.Any(static d =>
                d.ServiceType == typeof(ForgePluginRegistration)
                && d.ImplementationInstance is ForgePluginRegistration r
                && r.PluginType == typeof(TPlugin)
            )
        )
        {
            return builder;
        }

        var plugin = new TPlugin();
        var name = plugin.Name;
        if (!ForgePluginRules.IsValidName(name))
        {
            throw new ArgumentException(
                $"The plugin name of {typeof(TPlugin).Name} is invalid; it must match ^[a-z][a-z0-9-]{{0,31}}$."
            );
        }

        var registration = new ForgePluginRegistration(typeof(TPlugin), name);
        plugin.Configure(new ForgePluginBuilder(registration));
        _ = builder.Services.AddSingleton(registration);
        return builder;
    }

    /// <summary>Configures the service collection from a plugin or host, for options, services and Pulse event handlers.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">The configuration; runs immediately.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder ConfigureServices(
        this IForgeCmsBuilder builder,
        Action<IServiceCollection> configure
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        configure(builder.Services);
        return builder;
    }
}
