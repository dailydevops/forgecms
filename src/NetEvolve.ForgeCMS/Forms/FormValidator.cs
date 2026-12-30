namespace NetEvolve.ForgeCMS.Forms;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Stops the host at start when a registered form has no component for its <c>FormTemplate&lt;TForm&gt;</c> slot.</summary>
internal sealed class FormValidator(IForgeTemplateResolver resolver) : IValidateOptions<FormEndpointOptions>
{
    public ValidateOptionsResult Validate(string? name, FormEndpointOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var missing = options
            .Forms.Values.Where(f => resolver.Resolve(f.Slot) is null)
            .OrderBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => $"'{f.Name}' (slot FormTemplate<{f.FormType.Name}>)")
            .ToList();
        return missing.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"No component is registered for the forms: {string.Join(", ", missing)}. Register one with ReplaceTemplate<FormTemplate<TForm>, TComponent>()."
            );
    }
}
