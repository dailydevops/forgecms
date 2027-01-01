namespace NetEvolve.ForgeCMS.Benchmarks.Search;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Synthetic search content. The index types are internal, so they are reached through reflection.</summary>
internal static class SearchContent
{
    internal static string Body(int length, MatchPosition match)
    {
        var filler = string.Concat(
            Enumerable.Repeat("lorem ipsum dolor sit amet consectetur adipiscing elit ", (length / 40) + 1)
        );
        return match switch
        {
            MatchPosition.Early => ("needle " + filler)[..length],
            MatchPosition.Late => filler[..(length - 7)] + " needle",
            _ => filler[..length],
        };
    }

    // 50 documents with the same body.
    internal static List<SearchDocument> Documents(string title, string body) =>
        [
            .. Enumerable
                .Range(0, 50)
                .Select(i => new SearchDocument
                {
                    Path = new ContentPath(string.Create(CultureInfo.InvariantCulture, $"posts/s{i:D2}.md")),
                    Title = title,
                    Body = body,
                }),
        ];

    internal static ISearchIndex NewIndex() =>
        (ISearchIndex)
            Activator.CreateInstance(
                typeof(ForgeCmsServiceCollectionExtensions).Assembly.GetType(
                    "NetEvolve.ForgeCMS.Search.InvertedSearchIndex",
                    throwOnError: true
                )!,
                nonPublic: true
            )!;
}
