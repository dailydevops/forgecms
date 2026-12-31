namespace NetEvolve.ForgeCMS.Tests.Unit.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class SlotResolver : IForgeTemplateResolver
{
    public Type? Resolve(Type slot) => slot == typeof(AsyncSlot) ? typeof(AsyncComponent) : null;
}
