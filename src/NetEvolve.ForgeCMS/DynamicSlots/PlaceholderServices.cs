namespace NetEvolve.ForgeCMS.DynamicSlots;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// A service provider that answers <see cref="IForgeTemplateResolver"/> with the placeholder component for every dynamic
/// slot and passes everything else on, keyed services included.
/// </summary>
internal sealed class PlaceholderServices(IServiceProvider inner, DynamicSlotSet slots) : IKeyedServiceProvider
{
    private readonly PlaceholderResolver _resolver = new(
        (IForgeTemplateResolver)inner.GetService(typeof(IForgeTemplateResolver))!,
        slots
    );

    public object? GetService(Type serviceType) =>
        serviceType == typeof(IForgeTemplateResolver) ? _resolver : inner.GetService(serviceType);

    public object? GetKeyedService(Type serviceType, object? serviceKey) =>
        (inner as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);

    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
        inner is IKeyedServiceProvider keyed
            ? keyed.GetRequiredKeyedService(serviceType, serviceKey)
            : throw new InvalidOperationException("The service provider does not support keyed services.");

    private sealed class PlaceholderResolver(IForgeTemplateResolver inner, DynamicSlotSet slots)
        : IForgeTemplateResolver
    {
        public Type? Resolve(Type slot) =>
            slots.IsDynamic(slot) ? typeof(DynamicSlotPlaceholder<>).MakeGenericType(slot) : inner.Resolve(slot);
    }
}
