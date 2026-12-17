namespace NetEvolve.ForgeCMS.Rendering;

/// <summary>Optionally replaces the root component of a page render (a component with the parameters of <c>ForgeTemplate</c>).</summary>
internal interface IRootComponentProvider
{
    /// <summary>Gets the root component type, or <see langword="null"/> to render the plain template root.</summary>
    Type? Root { get; }
}
