namespace NetEvolve.ForgeCMS.Markdown.Directives;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Options;

/// <summary>
/// Maps directive names to their slot and model binder. Built once at startup. The page renderer calls
/// <see cref="DirectivePlaceholders.Enumerate"/> on a fragment and <see cref="Resolve(DirectivePlaceholder, RenderFragment?)"/> for each placeholder.
/// </summary>
public sealed class DirectiveRegistry
{
    private readonly Dictionary<string, DirectiveRegistration> _registrations;

    internal DirectiveRegistry(IOptions<DirectiveOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _registrations = new Dictionary<string, DirectiveRegistration>(
            options.Value.Registrations,
            StringComparer.Ordinal
        );
    }

    internal bool Contains(string name) => _registrations.ContainsKey(name);

    /// <summary>Resolves a placeholder to its slot type and bound model.</summary>
    /// <param name="placeholder">A placeholder from <see cref="DirectivePlaceholders.Enumerate"/>.</param>
    /// <param name="content">
    /// The inner content for the model's <see cref="RenderFragment"/>. When omitted, the placeholder's inner HTML is emitted as markup;
    /// pass your own fragment to expand nested placeholders first.
    /// </param>
    /// <returns>The slot and model, or <see langword="null"/> when no directive of that name is registered.</returns>
    public BoundDirective? Resolve(DirectivePlaceholder placeholder, RenderFragment? content = null) =>
        Resolve(placeholder, content, null);

    // The page language reaches a model with a settable string Language; only the page renderer knows it.
    internal BoundDirective? Resolve(DirectivePlaceholder placeholder, RenderFragment? content, string? language)
    {
        ArgumentNullException.ThrowIfNull(placeholder);

        if (!_registrations.TryGetValue(placeholder.Name, out var registration))
        {
            return null;
        }

        var html = placeholder.InnerHtml;
        var attributes = new Dictionary<string, string>(placeholder.Attributes, StringComparer.OrdinalIgnoreCase);
        var model = registration.Bind(attributes, content ?? (builder => builder.AddMarkupContent(0, html)), language);
        return new BoundDirective(registration.Slot, model);
    }
}
