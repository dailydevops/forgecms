namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using System.Reflection;

/// <summary>
/// The validated contributions of one plugin. <c>AddForgeCmsPlugin</c> registers one instance per plugin as a singleton; the core applies
/// them at start, the admin (when installed) reads <c>IEnumerable&lt;ForgePluginRegistration&gt;</c> from the service provider.
/// </summary>
public sealed class ForgePluginRegistration
{
    internal ForgePluginRegistration(Type pluginType, string name)
    {
        PluginType = pluginType;
        Name = name;
    }

    /// <summary>Gets the plugin type.</summary>
    public Type PluginType { get; }

    /// <summary>Gets the plugin name.</summary>
    public string Name { get; }

    /// <summary>Gets the directives.</summary>
    public IReadOnlyList<ForgePluginDirective> Directives => DirectiveList;

    /// <summary>Gets the default components of slots, including those of the directives.</summary>
    public IReadOnlyList<ForgePluginTemplate> Templates => TemplateList;

    /// <summary>Gets the head components, in registration order.</summary>
    public IReadOnlyList<Type> HeadContributions => HeadList;

    /// <summary>Gets the Content Security Policy sources.</summary>
    public IReadOnlyList<ForgePluginContentSecurityPolicySource> ContentSecurityPolicySources => CspList;

    /// <summary>Gets the assemblies whose routable components are admin pages.</summary>
    public IReadOnlyList<Assembly> AdminAssemblies => AssemblyList;

    /// <summary>Gets the admin navigation entries.</summary>
    public IReadOnlyList<ForgeAdminNavigationItem> AdminNavigation => NavigationList;

    /// <summary>Gets the groups of <c>robots.txt</c> rules, in registration order; the core validates and merges them.</summary>
    public IReadOnlyList<RobotsGroup> RobotsGroups => RobotsList;

    /// <summary>Gets the diagnostic codes with their resources, in registration order.</summary>
    public IReadOnlyList<ForgePluginDiagnosticTexts> DiagnosticTexts => DiagnosticTextList;

    /// <summary>Gets the documents, in registration order; the core checks them against its own and other plugins' documents at start.</summary>
    public IReadOnlyList<ForgePluginDocument> Documents => DocumentList;

    internal List<ForgePluginDocument> DocumentList { get; } = [];

    internal List<ForgePluginDirective> DirectiveList { get; } = [];

    internal List<ForgePluginTemplate> TemplateList { get; } = [];

    internal List<Type> HeadList { get; } = [];

    internal List<ForgePluginContentSecurityPolicySource> CspList { get; } = [];

    internal List<Assembly> AssemblyList { get; } = [];

    internal List<ForgeAdminNavigationItem> NavigationList { get; } = [];

    internal List<RobotsGroup> RobotsList { get; } = [];

    internal List<ForgePluginDiagnosticTexts> DiagnosticTextList { get; } = [];
}
