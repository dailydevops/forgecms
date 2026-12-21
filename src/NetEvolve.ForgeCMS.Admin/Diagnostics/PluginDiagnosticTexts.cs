namespace NetEvolve.ForgeCMS.Admin.Diagnostics;

using System.Collections.Frozen;
using Microsoft.Extensions.Localization;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// The texts of the diagnostic codes of plugins. The codes and the resources come from the registrations (data only); a text is
/// looked up by the key <c>Diag.{Code}</c> and filled with the declared arguments. Whatever goes wrong (no key, an undeclared or missing
/// value, a culture without resources, an exception of the localizer), the English message of the entry is the result. The result is plain
/// text, cleaned of control characters; the page outputs it encoded.
/// </summary>
internal sealed class PluginDiagnosticTexts
{
    private readonly FrozenDictionary<string, (Type Resources, FrozenSet<string> Arguments)> _codes;
    private readonly IStringLocalizerFactory _factory;

    public PluginDiagnosticTexts(IEnumerable<ForgePluginRegistration> plugins, IStringLocalizerFactory factory)
    {
        _factory = factory;
        // The start already stops when two plugins claim a code; here the first one in plugin order wins, so the lookup is total.
        var map = new Dictionary<string, (Type, FrozenSet<string>)>(StringComparer.Ordinal);
        foreach (var plugin in plugins.OrderBy(static p => p.Name, StringComparer.Ordinal))
        {
            foreach (var texts in plugin.DiagnosticTexts)
            {
                foreach (var code in texts.Codes)
                {
                    _ = map.TryAdd(code.Code, (texts.Resources, code.Arguments.ToFrozenSet(StringComparer.Ordinal)));
                }
            }
        }

        _codes = map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Gets the text of an entry whose code a plugin declared; the English message otherwise.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The text.</returns>
    internal string Of(ContentDiagnosticEntry entry)
    {
        if (!_codes.TryGetValue(entry.Code, out var declared))
        {
            return entry.Message;
        }

        try
        {
            var template = _factory.Create(declared.Resources)[$"Diag.{entry.Code}"];
            if (template.ResourceNotFound)
            {
                return entry.Message;
            }

            var values = entry.Arguments.Values;
            var text = DiagnosticTexts.Fill(template.Value, name =>
                declared.Arguments.Contains(name) && values.TryGetValue(name, out var v) ? v : null
            );
            return text is null ? entry.Message : ContentDiagnosticText.Clean(text);
        }
        // A plugin's resources must never break the page; every failure falls back to the message.
        catch (Exception)
        {
            return entry.Message;
        }
    }
}
