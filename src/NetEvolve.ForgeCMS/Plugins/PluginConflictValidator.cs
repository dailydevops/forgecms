namespace NetEvolve.ForgeCMS.Plugins;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Markdown.Directives;

/// <summary>Stops the start when plugins conflict: same plugin name, same directive name, a built-in directive name, the same slot, the same document address, or the same diagnostic code.</summary>
internal sealed class PluginConflictValidator(IEnumerable<ForgePluginRegistration> plugins)
    : IValidateOptions<ForgePluginOptions>
{
    public ValidateOptionsResult Validate(string? name, ForgePluginOptions options)
    {
        var all = ForgePluginSet.Ordered(plugins);
        var failures = new List<string>();

        foreach (var group in all.GroupBy(static p => p.Name, StringComparer.Ordinal).Where(static g => g.Count() > 1))
        {
            failures.Add(
                $"The plugin name '{group.Key}' is used by several plugins: {string.Join(", ", group.Select(static p => p.PluginType.Name))}."
            );
        }

        foreach (var plugin in all)
        {
            foreach (var directive in plugin.Directives)
            {
                if (
                    ForgeCmsDirectivesServiceCollectionExtensions.BuiltInNames.Contains(
                        directive.Name,
                        StringComparer.Ordinal
                    )
                )
                {
                    failures.Add($"The plugin '{plugin.Name}' uses the built-in directive name '{directive.Name}'.");
                }

                try
                {
                    _ = DirectiveRegistration.Create(directive.Name, directive.Slot);
                }
                catch (ArgumentException ex)
                {
                    failures.Add(
                        $"The directive '{directive.Name}' of the plugin '{plugin.Name}' is unusable: {ex.Message}"
                    );
                }
            }
        }

        foreach (
            var group in all.SelectMany(static p => p.Directives.Select(d => (Plugin: p.Name, Name: d.Name)))
                .GroupBy(static x => x.Name, StringComparer.Ordinal)
                .Where(static g => g.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal).Count() > 1)
        )
        {
            failures.Add(
                $"The directive name '{group.Key}' is used by several plugins: {string.Join(", ", group.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal))}."
            );
        }

        foreach (
            var group in all.SelectMany(static p => p.Templates.Select(t => (Plugin: p.Name, Slot: t.Slot)))
                .GroupBy(static x => x.Slot)
                .Where(static g => g.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal).Count() > 1)
        )
        {
            failures.Add(
                $"The slot {group.Key.Name} is filled by several plugins: {string.Join(", ", group.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal))}."
            );
        }

        foreach (
            var group in all.SelectMany(static p =>
                    p.DiagnosticTexts.SelectMany(static t => t.Codes).Select(c => (Plugin: p.Name, c.Code))
                )
                .GroupBy(static x => x.Code, StringComparer.OrdinalIgnoreCase)
                .Where(static g => g.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal).Count() > 1)
        )
        {
            failures.Add(
                $"The diagnostic code '{group.Key}' is claimed by several plugins: {string.Join(", ", group.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal))}."
            );
        }

        foreach (
            var group in all.SelectMany(static p => p.Documents.Select(d => (Plugin: p.Name, d.Address)))
                .GroupBy(static x => x.Address, StringComparer.Ordinal)
                .Where(static g => g.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal).Count() > 1)
        )
        {
            failures.Add(
                $"The document address '{group.Key}' is used by several plugins: {string.Join(", ", group.Select(static x => x.Plugin).Distinct(StringComparer.Ordinal))}."
            );
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
