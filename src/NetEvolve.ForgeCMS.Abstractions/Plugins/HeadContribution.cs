namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Base class of a component a plugin adds to the page head; unlike a slot, any number of components render.</summary>
public abstract class HeadContribution : ForgeTemplate<HeadModel>;
