namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Marks a slot that a theme need not provide. The start does not fail when a marked slot has no component, and
/// <see cref="ForgeTemplate"/> renders nothing for it. Slots without this attribute are required.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class OptionalSlotAttribute : Attribute;
