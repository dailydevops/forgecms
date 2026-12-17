namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Looks up the component that renders a slot, after theme registration and <c>ReplaceTemplate</c> were applied.</summary>
public interface IForgeTemplateResolver
{
    /// <summary>Gets the component registered for a slot.</summary>
    /// <param name="slot">The slot type.</param>
    /// <returns>The component type, or <see langword="null"/> when none is registered.</returns>
    Type? Resolve(Type slot);
}
