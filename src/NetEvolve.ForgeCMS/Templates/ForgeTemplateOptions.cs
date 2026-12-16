namespace NetEvolve.ForgeCMS.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Collects template registrations; they are applied in order, so the last registration for a slot wins.</summary>
public sealed class ForgeTemplateOptions
{
    /// <summary>Gets the registrations applied to the registry at startup.</summary>
    public IList<Action<IForgeTemplateRegistry>> Registrations { get; } = [];
}
