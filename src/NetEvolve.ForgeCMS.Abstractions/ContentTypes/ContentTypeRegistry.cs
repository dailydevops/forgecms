namespace NetEvolve.ForgeCMS.Abstractions.ContentTypes;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// The registered content types by name. A collection names its content type by its own name: the content type
/// registered as <c>posts</c> applies to the items of the collection <c>posts</c>.
/// </summary>
public sealed class ContentTypeRegistry
{
    private readonly Dictionary<string, Type> _types = new(StringComparer.Ordinal);

    /// <summary>Gets the registered content types by name.</summary>
    public IReadOnlyDictionary<string, Type> Types => _types;

    internal void Add(string name, Type type)
    {
        if (_types.TryGetValue(name, out var existing) && existing != type)
        {
            throw new ArgumentException(
                $"The content type name '{name}' is already registered for {existing.Name}.",
                nameof(name)
            );
        }

        _types[name] = type;
    }

    /// <summary>Validates the front matter of an item against the content type of its collection.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The errors; empty when the item is valid or its collection has no content type.</returns>
    public IReadOnlyList<ContentFieldError> Validate(ContentItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!_types.TryGetValue(item.Collection, out var type))
        {
            return [];
        }

        _ = ContentTypeBinder.Bind(item, type, out var errors);
        return errors;
    }
}
