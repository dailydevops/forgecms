namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A parsed content file as the route rules see it.</summary>
/// <param name="Id">The id of the item.</param>
/// <param name="Title">The stored title, or <see langword="null"/>.</param>
/// <param name="Date">The date, or <see langword="null"/>.</param>
/// <param name="Order">The order, or <see langword="null"/>.</param>
/// <param name="Values">Every front matter entry.</param>
/// <param name="Body">The body; only needed for an <c>_index.md</c>.</param>
internal sealed record RouteDocument(
    Guid Id,
    string? Title,
    DateTimeOffset? Date,
    int? Order,
    IReadOnlyDictionary<string, object?> Values,
    string Body
);
