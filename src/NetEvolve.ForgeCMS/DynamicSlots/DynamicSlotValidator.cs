namespace NetEvolve.ForgeCMS.DynamicSlots;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>Rejects at startup a dynamic slot whose model the fill cannot rebuild.</summary>
internal sealed class DynamicSlotValidator : IValidateOptions<DynamicSlotOptions>
{
    public ValidateOptionsResult Validate(string? name, DynamicSlotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var unsupported = options
            .Slots.Where(s => !PageModelBuilder.BuildableSlots.Contains(s))
            .Select(s => s.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        return unsupported.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"These slots cannot be dynamic: {string.Join(", ", unsupported)}. Only the layout and its parts (SiteLayout, Header, Sidebar, Footer) and the content slot of a page can be."
            );
    }
}
