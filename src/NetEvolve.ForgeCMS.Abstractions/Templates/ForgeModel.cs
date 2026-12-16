namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using System.Collections.Immutable;

/// <summary>Base of all template models. Carries a typed, immutable extension bag keyed by type.</summary>
public record ForgeModel
{
    internal ImmutableDictionary<Type, object> Extensions { get; init; } = ImmutableDictionary<Type, object>.Empty;

    /// <summary>Gets the extension of type <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The extension type.</typeparam>
    /// <returns>The extension, or <see langword="null"/> when none is set.</returns>
    public T? GetExtension<T>()
        where T : class => Extensions.TryGetValue(typeof(T), out var value) ? (T)value : null;

    /// <summary>Returns a copy of this model, of the same runtime type, with the extension set or replaced.</summary>
    /// <typeparam name="T">The extension type.</typeparam>
    /// <param name="value">The extension value.</param>
    /// <returns>The copy; this instance is unchanged.</returns>
    public ForgeModel WithExtension<T>(T value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        return this with { Extensions = Extensions.SetItem(typeof(T), value) };
    }
}
