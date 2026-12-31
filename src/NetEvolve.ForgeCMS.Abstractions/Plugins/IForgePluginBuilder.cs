namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Collects the contributions of one plugin. Every method returns the builder, for chaining.</summary>
public interface IForgePluginBuilder
{
    /// <summary>Gets the name of the plugin that is being configured.</summary>
    string PluginName { get; }

    /// <summary>Registers a Markdown directive and the component that renders it by default.</summary>
    /// <typeparam name="TSlot">The directive slot class, deriving from <c>ForgeDirective&lt;TModel&gt;</c>, declared in the plugin's assembly.</typeparam>
    /// <typeparam name="TComponent">The default component; it inherits the slot.</typeparam>
    /// <param name="name">The directive name: letters, digits and <c>-</c>.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">The name is invalid, the name is used twice by this plugin, or <typeparamref name="TSlot"/> is no directive slot of the plugin.</exception>
    IForgePluginBuilder AddDirective<TSlot, TComponent>(string name)
        where TSlot : ComponentBase
        where TComponent : TSlot;

    /// <summary>
    /// Registers a document at a fixed address (without layout, for example <c>/llms.txt</c>) and the component that renders it by default; implies
    /// <see cref="UseTemplate{TSlot, TComponent}"/> (registering the same slot and component again is not an error). The address follows the rules
    /// of core documents: it starts with <c>/</c>, has no trailing slash, every segment uses <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c> and <c>-</c>
    /// and does not start with a dot, and the last segment ends with <c>.xml</c> or <c>.txt</c>. Real content at the address wins at run time.
    /// An address that collides with a core document, a document of the host or of another plugin, or lies on a reserved prefix, stops the start.
    /// The rendered output is limited to 16 MiB; more answers <c>500</c> and is logged.
    /// </summary>
    /// <typeparam name="TSlot">The slot class, deriving from <see cref="ForgeTemplate{TModel}"/>; own to the plugin's assembly or optional.</typeparam>
    /// <typeparam name="TComponent">The default component; it inherits the slot.</typeparam>
    /// <typeparam name="TModel">The model of the slot.</typeparam>
    /// <param name="address">The address.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="createModel">Creates the model for one render; it may use services of the provider (for example the route index).</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> or <paramref name="createModel"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The address is invalid or used twice by this plugin, or the slot rules of <see cref="UseTemplate{TSlot, TComponent}"/> are broken.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="contentType"/> is not a member of <see cref="ForgeDocumentContentType"/>.</exception>
    IForgePluginBuilder AddDocument<TSlot, TComponent, TModel>(
        string address,
        ForgeDocumentContentType contentType,
        Func<IServiceProvider, CancellationToken, ValueTask<TModel>> createModel
    )
        where TSlot : ForgeTemplate<TModel>
        where TComponent : TSlot
        where TModel : ForgeModel;

    /// <summary>
    /// Supplies the default component of a slot. Allowed for slots declared in the plugin's own assembly and for slots marked
    /// <see cref="Templates.OptionalSlotAttribute"/>; not for a required slot of the theme contract (the host uses <c>ReplaceTemplate</c> for that).
    /// </summary>
    /// <typeparam name="TSlot">The slot type.</typeparam>
    /// <typeparam name="TComponent">The component; it inherits the slot.</typeparam>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">The slot is no slot, is neither own nor optional, or this plugin already fills it.</exception>
    IForgePluginBuilder UseTemplate<TSlot, TComponent>()
        where TSlot : ComponentBase
        where TComponent : TSlot;

    /// <summary>
    /// Adds a component to the <c>&lt;head&gt;</c> of every page whose theme renders <see cref="HeadContributions"/>. All contributions render,
    /// ordered by plugin name, then registration order. Each renders on its own; one that fails is left out with a warning.
    /// </summary>
    /// <typeparam name="TComponent">The component.</typeparam>
    /// <returns>The builder.</returns>
    IForgePluginBuilder AddHeadContribution<TComponent>()
        where TComponent : HeadContribution;

    /// <summary>
    /// Adds a source to the Content Security Policy. The policy only grows by an exact <c>https</c> origin in one of the
    /// directives of <see cref="ForgeContentSecurityPolicyDirective"/>, which includes <c>script-src</c> (the origin's code then runs on every page, including the admin, without subresource integrity) but not <c>style-src</c>, <c>default-src</c> or <c>form-action</c>; keywords, wildcards, schemes, paths, IP addresses and other directives are not expressible.
    /// </summary>
    /// <param name="directive">The directive to extend.</param>
    /// <param name="source">An origin such as <c>https://giscus.app</c>, optionally with a port. Internationalized host names are given in punycode.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">The source is not an exact https origin.</exception>
    IForgePluginBuilder AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective directive, string source);

    /// <summary>
    /// Makes the routable components (<c>@page</c>) of the assembly of <typeparamref name="TMarker"/> pages of the admin, when the admin is installed.
    /// Every route of the assembly must start with the segments <c>/plugins/{name}</c>. The pages fall under the admin policy; nothing here lowers that.
    /// </summary>
    /// <typeparam name="TMarker">Any type of the plugin assembly.</typeparam>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">A route of the assembly is not below <c>/plugins/{name}</c>.</exception>
    IForgePluginBuilder AddAdminPages<TMarker>();

    /// <summary>Adds an entry to the admin navigation, when the admin is installed.</summary>
    /// <param name="title">The visible text, 1 to 64 characters, no control characters; always encoded when rendered.</param>
    /// <param name="path">An address below <c>/plugins/{name}</c>: lowercase letters, digits, <c>-</c>, <c>_</c> and <c>/</c>, at most 128 characters.</param>
    /// <param name="order">The sort key; built-in entries come first.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">The title or the path breaks the rules above.</exception>
    IForgePluginBuilder AddAdminNavigationItem(string title, string path, int order = 1000);

    /// <summary>
    /// Adds an entry to the admin navigation that is rendered only for users who hold <paramref name="requiredRight"/>. State the same right
    /// on the page with <see cref="RequiresAdminRightAttribute"/>; the entry's right is not derived from the page.
    /// </summary>
    /// <param name="title">The visible text, 1 to 64 characters, no control characters; always encoded when rendered.</param>
    /// <param name="path">An address below <c>/plugins/{name}</c>: lowercase letters, digits, <c>-</c>, <c>_</c> and <c>/</c>, at most 128 characters.</param>
    /// <param name="requiredRight">The right the user needs to see the entry.</param>
    /// <param name="order">The sort key; built-in entries come first.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">The title or the path breaks the rules above.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requiredRight"/> is not a member of <see cref="CmsRight"/>.</exception>
    IForgePluginBuilder AddAdminNavigationItem(string title, string path, CmsRight requiredRight, int order = 1000);

    /// <summary>
    /// Adds rules for one crawler to the <c>/robots.txt</c> the core serves. The plugin hands over data only; the core checks it
    /// when it builds the document, drops (and reports) a user agent or rule that is not valid or exceeds a limit, and merges the groups
    /// of all plugins ordered by plugin name, then registration order. Groups of the same user agent (ignoring case) become one group and a rule
    /// is written once. A plugin cannot add raw lines, comments or sitemap lines.
    /// </summary>
    /// <param name="userAgent">The user agent token, or <c>*</c>.</param>
    /// <param name="rules">The rules, in order; the list is copied.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="userAgent"/> or <paramref name="rules"/> is <see langword="null"/>, or <paramref name="rules"/> contains <see langword="null"/>.</exception>
    IForgePluginBuilder AddRobotsGroup(string userAgent, IEnumerable<RobotsRule> rules);

    /// <summary>
    /// Declares the diagnostic codes of this plugin and the resources that hold their texts (neutral English plus one resx per language, key
    /// <c>Diag.{Code}</c>, placeholders <c>{argumentName}</c> for the declared arguments only). The admin shows the text in its language for an
    /// entry with such a code; without a text it shows the English message of the entry. A plugin never replaces the text of a core code.
    /// Only types, strings and resources cross the boundary; no plugin code runs while the admin renders.
    /// </summary>
    /// <typeparam name="TResources">The resource marker type of the plugin.</typeparam>
    /// <param name="codes">The codes. A code matches <c>^[A-Za-z][A-Za-z0-9]{0,63}$</c>, starts with the plugin name (ignoring case; hyphens of the name are left out), is no core code and is not used twice by the plugin; a plugin has at most 50 codes. An argument name has 1 to 32 ASCII letters or digits and starts with a letter; at most 6 per code.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="codes"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A code or an argument name breaks the rules above.</exception>
    IForgePluginBuilder AddDiagnosticTexts<TResources>(params ForgePluginDiagnosticCode[] codes);
}
