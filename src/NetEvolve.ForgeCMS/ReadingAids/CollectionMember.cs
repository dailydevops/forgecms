namespace NetEvolve.ForgeCMS.ReadingAids;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One publicly listed post of a collection and language, reduced to what the aids need.</summary>
internal sealed record CollectionMember(
    ContentPath Path,
    string Title,
    Uri Url,
    DateTimeOffset? Date,
    string? Series,
    int? SeriesOrder,
    string Summary,
    bool Draft,
    string Collection
);
