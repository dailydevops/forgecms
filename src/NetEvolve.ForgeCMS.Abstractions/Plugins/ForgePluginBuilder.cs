namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Templates;

internal sealed class ForgePluginBuilder(ForgePluginRegistration registration) : IForgePluginBuilder
{
    public string PluginName => registration.Name;

    public IForgePluginBuilder AddDirective<TSlot, TComponent>(string name)
        where TSlot : ComponentBase
        where TComponent : TSlot
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!ForgePluginRules.IsValidDirectiveName(name))
        {
            throw new ArgumentException("A directive name has letters, digits and '-'.", nameof(name));
        }

        if (!DerivesFromGeneric(typeof(TSlot), typeof(ForgeDirective<>)))
        {
            throw new ArgumentException($"{typeof(TSlot).Name} is not a ForgeDirective<TModel> slot.", nameof(name));
        }

        if (registration.DirectiveList.Exists(d => d.Name == name))
        {
            throw new ArgumentException(
                $"The plugin '{PluginName}' registers the directive '{name}' twice.",
                nameof(name)
            );
        }

        _ = UseTemplate<TSlot, TComponent>();
        registration.DirectiveList.Add(new ForgePluginDirective(name, typeof(TSlot)));
        return this;
    }

    public IForgePluginBuilder AddDocument<TSlot, TComponent, TModel>(
        string address,
        ForgeDocumentContentType contentType,
        Func<IServiceProvider, CancellationToken, ValueTask<TModel>> createModel
    )
        where TSlot : ForgeTemplate<TModel>
        where TComponent : TSlot
        where TModel : ForgeModel
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(createModel);
        if (!Enum.IsDefined(contentType))
        {
            throw new ArgumentOutOfRangeException(nameof(contentType));
        }

        if (ForgePluginRules.ValidateDocumentAddress(address) is { } reason)
        {
            throw new ArgumentException($"The document address '{address}' is invalid: {reason}.", nameof(address));
        }

        if (registration.DocumentList.Exists(d => d.Address == address))
        {
            throw new ArgumentException(
                $"The plugin '{PluginName}' registers the document '{address}' twice.",
                nameof(address)
            );
        }

        // Several documents on one slot are fine; a different component for a slot already filled is the usual UseTemplate error.
        if (!registration.TemplateList.Contains(new ForgePluginTemplate(typeof(TSlot), typeof(TComponent))))
        {
            _ = UseTemplate<TSlot, TComponent>();
        }

        registration.DocumentList.Add(
            new ForgePluginDocument(
                address,
                contentType,
                typeof(TSlot),
                typeof(TComponent),
                typeof(TModel),
                async (sp, ct) => await createModel(sp, ct).ConfigureAwait(false)
            )
        );
        return this;
    }

    public IForgePluginBuilder UseTemplate<TSlot, TComponent>()
        where TSlot : ComponentBase
        where TComponent : TSlot
    {
        var slot = typeof(TSlot);
        if (!DerivesFromGeneric(slot, typeof(ForgeTemplate<>)))
        {
            throw new ArgumentException($"{slot.Name} is not a slot (it does not derive from ForgeTemplate<TModel>).");
        }

        if (typeof(TComponent).IsAbstract)
        {
            throw new ArgumentException($"{typeof(TComponent).Name} is abstract and cannot render a slot.");
        }

        // A required slot of the theme contract (or of any other assembly) is not the plugin's to fill.
        if (
            !slot.IsDefined(typeof(OptionalSlotAttribute), inherit: false)
            && slot.Assembly != registration.PluginType.Assembly
        )
        {
            throw new ArgumentException(
                $"The plugin '{PluginName}' may fill only slots of its own assembly or optional slots, not {slot.Name}."
            );
        }

        if (registration.TemplateList.Exists(t => t.Slot == slot))
        {
            throw new ArgumentException($"The plugin '{PluginName}' fills the slot {slot.Name} twice.");
        }

        registration.TemplateList.Add(new ForgePluginTemplate(slot, typeof(TComponent)));
        return this;
    }

    public IForgePluginBuilder AddHeadContribution<TComponent>()
        where TComponent : HeadContribution
    {
        if (typeof(TComponent).IsAbstract)
        {
            throw new ArgumentException($"{typeof(TComponent).Name} is abstract.");
        }

        if (!registration.HeadList.Contains(typeof(TComponent)))
        {
            registration.HeadList.Add(typeof(TComponent));
        }

        return this;
    }

    public IForgePluginBuilder AddContentSecurityPolicySource(
        ForgeContentSecurityPolicyDirective directive,
        string source
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!Enum.IsDefined(directive))
        {
            throw new ArgumentOutOfRangeException(nameof(directive));
        }

        var origin = ForgePluginRules.NormalizeOrigin(source)
            ?? throw new ArgumentException(
                "The source is not an exact https origin (https://host or https://host:port).",
                nameof(source)
            );
        var entry = new ForgePluginContentSecurityPolicySource(directive, origin);
        if (!registration.CspList.Contains(entry))
        {
            registration.CspList.Add(entry);
        }

        return this;
    }

    public IForgePluginBuilder AddRobotsGroup(string userAgent, IEnumerable<RobotsRule> rules)
    {
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentNullException.ThrowIfNull(rules);
        var copy = rules.ToArray();
        if (Array.Exists(copy, static r => r is null))
        {
            throw new ArgumentNullException(nameof(rules), "A rule is null.");
        }

        registration.RobotsList.Add(new RobotsGroup(userAgent, copy));
        return this;
    }

    public IForgePluginBuilder AddDiagnosticTexts<TResources>(params ForgePluginDiagnosticCode[] codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        if (Array.Exists(codes, static c => c is null))
        {
            throw new ArgumentNullException(nameof(codes), "A code is null.");
        }

        var known = registration
            .DiagnosticTextList.SelectMany(static t => t.Codes)
            .Select(static c => c.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in codes)
        {
            var code = entry.Code;
            if (!ForgePluginRules.IsValidDiagnosticCode(code))
            {
                throw new ArgumentException(
                    $"The diagnostic code '{code}' must match ^[A-Za-z][A-Za-z0-9]{{0,63}}$.",
                    nameof(codes)
                );
            }

            if (!ForgePluginRules.StartsWithPluginName(code, PluginName))
            {
                throw new ArgumentException(
                    $"The diagnostic code '{code}' must start with the plugin name '{PluginName}'.",
                    nameof(codes)
                );
            }

            if (ForgePluginRules.IsCoreCode(code))
            {
                throw new ArgumentException($"The diagnostic code '{code}' is a core code.", nameof(codes));
            }

            if (!known.Add(code))
            {
                throw new ArgumentException(
                    $"The plugin '{PluginName}' declares the diagnostic code '{code}' twice.",
                    nameof(codes)
                );
            }

            if (known.Count > ForgePluginRules.MaxDiagnosticCodes)
            {
                throw new ArgumentException(
                    $"A plugin has at most {ForgePluginRules.MaxDiagnosticCodes} diagnostic codes.",
                    nameof(codes)
                );
            }

            if (
                entry.Arguments.Count > ForgePluginRules.MaxDiagnosticArguments
                || entry.Arguments.Any(static a => !ForgePluginRules.IsValidArgumentName(a))
                || entry.Arguments.Distinct(StringComparer.Ordinal).Count() != entry.Arguments.Count
            )
            {
                throw new ArgumentException(
                    $"The arguments of the diagnostic code '{code}' are at most {ForgePluginRules.MaxDiagnosticArguments} distinct names of 1 to 32 ASCII letters or digits, starting with a letter.",
                    nameof(codes)
                );
            }
        }

        if (codes.Length > 0)
        {
            registration.DiagnosticTextList.Add(new ForgePluginDiagnosticTexts(typeof(TResources), [.. codes]));
        }

        return this;
    }

    public IForgePluginBuilder AddAdminPages<TMarker>()
    {
        var assembly = typeof(TMarker).Assembly;
        var outside = ForgePluginRules.RoutesOutsidePrefix(assembly, PluginName);
        if (outside.Count > 0)
        {
            throw new ArgumentException(
                $"Every admin route of a plugin must start with '/plugins/{PluginName}'; found: {string.Join(", ", outside.Take(5))}."
            );
        }

        if (!registration.AssemblyList.Contains(assembly))
        {
            registration.AssemblyList.Add(assembly);
        }

        return this;
    }

    public IForgePluginBuilder AddAdminNavigationItem(string title, string path, int order = 1000) =>
        AddNavigationItem(title, path, order, null);

    public IForgePluginBuilder AddAdminNavigationItem(
        string title,
        string path,
        CmsRight requiredRight,
        int order = 1000
    )
    {
        if (!Enum.IsDefined(requiredRight))
        {
            throw new ArgumentOutOfRangeException(nameof(requiredRight));
        }

        return AddNavigationItem(title, path, order, requiredRight);
    }

    private ForgePluginBuilder AddNavigationItem(string title, string path, int order, CmsRight? requiredRight)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(path);
        if (!ForgePluginRules.IsValidNavigationTitle(title))
        {
            throw new ArgumentException("A title has 1 to 64 characters and no control characters.", nameof(title));
        }

        if (!ForgePluginRules.IsValidNavigationPath(PluginName, path))
        {
            throw new ArgumentException(
                $"A path is below '/plugins/{PluginName}' and uses lowercase letters, digits, '-', '_' and '/' (at most 128 characters).",
                nameof(path)
            );
        }

        registration.NavigationList.Add(
            new ForgeAdminNavigationItem(title, path, order) { RequiredRight = requiredRight }
        );
        return this;
    }

    private static bool DerivesFromGeneric(Type type, Type definition)
    {
        for (var b = type.BaseType; b is not null; b = b.BaseType)
        {
            if (b.IsGenericType && b.GetGenericTypeDefinition() == definition)
            {
                return true;
            }
        }

        return false;
    }
}
