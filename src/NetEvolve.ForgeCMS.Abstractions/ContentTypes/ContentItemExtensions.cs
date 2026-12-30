namespace NetEvolve.ForgeCMS.Abstractions.ContentTypes;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Typed access to the front matter of a content item.</summary>
public static class ContentItemExtensions
{
    /// <summary>
    /// Binds the front matter to <typeparamref name="T"/> and validates it with DataAnnotations. Property names
    /// match front matter keys case-insensitively; <c>Title</c>, <c>Date</c>, <c>Draft</c> and <c>Order</c> fall back
    /// to the item. Use <c>[Required]</c>, not the <see langword="required"/> keyword.
    /// </summary>
    /// <typeparam name="T">The content type class.</typeparam>
    /// <param name="item">The item.</param>
    /// <returns>The bound instance.</returns>
    /// <exception cref="ContentValidationException">The front matter is invalid; names each field and the file.</exception>
    public static T As<T>(this ContentItem item)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(item);
        var instance = (T)ContentTypeBinder.Bind(item, typeof(T), out var errors);
        return errors.Count == 0 ? instance : throw new ContentValidationException(item.Path, errors);
    }
}
