namespace ForgePluginProject;

using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Registration of the plugin.</summary>
public static class GreetingExtensions
{
    /// <summary>Adds the plugin: <c>builder.Services.AddForgeCms().AddGreeting()</c>.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddGreeting(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddForgeCmsPlugin<GreetingPlugin>();
    }
}
