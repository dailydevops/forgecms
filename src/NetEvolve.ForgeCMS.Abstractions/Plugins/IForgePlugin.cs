namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// A plugin: a bundle of registrations, like <see cref="Templates.IForgeTheme"/> is for a theme. A plugin is a type in a NuGet package
/// that compiles against Abstractions only; nothing is loaded at run time. It is added by
/// <see cref="ForgeCmsBuilderPluginExtensions.AddForgeCmsPlugin{TPlugin}"/>, normally from the package's own <c>AddXyz()</c> extension on
/// <see cref="Hosting.IForgeCmsBuilder"/>.
/// </summary>
public interface IForgePlugin
{
    /// <summary>
    /// Gets the plugin name, which must match <c>^[a-z][a-z0-9-]{0,31}$</c>. The name is unique, decides the order in which plugins apply
    /// (ordinal) and is the prefix <c>/plugins/{name}</c> of the plugin's admin addresses.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Declares the contributions. Called once, while <c>AddXyz()</c> runs. A contribution that breaks a rule throws
    /// <see cref="ArgumentException"/> there, so the host does not start.
    /// </summary>
    /// <param name="plugin">The builder that collects the contributions.</param>
    void Configure(IForgePluginBuilder plugin);
}
