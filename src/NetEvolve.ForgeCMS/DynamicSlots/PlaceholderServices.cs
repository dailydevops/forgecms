namespace NetEvolve.ForgeCMS.DynamicSlots;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// A service provider that answers <see cref="IForgeTemplateResolver"/> with the placeholder component for every dynamic
/// slot and passes everything else on.
/// </summary>
internal sealed class PlaceholderServices(IServiceProvider inner, DynamicSlotSet slots) : IServiceProvider
{
    private readonly PlaceholderResolver _resolver = new(
        (IForgeTemplateResolver)inner.GetService(typeof(IForgeTemplateResolver))!,
        slots
    );

    public object? GetService(Type serviceType) =>
        serviceType == typeof(IForgeTemplateResolver) ? _resolver : inner.GetService(serviceType);

    private sealed class PlaceholderResolver(IForgeTemplateResolver inner, DynamicSlotSet slots)
        : IForgeTemplateResolver
    {
        public Type? Resolve(Type slot) =>
            slots.IsDynamic(slot) ? typeof(DynamicSlotPlaceholder<>).MakeGenericType(slot) : inner.Resolve(slot);
    }
}
