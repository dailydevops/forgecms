namespace NetEvolve.ForgeCMS.FlatFile.Content;

using System.Collections;
using System.Globalization;
using YamlDotNet.Serialization;

/// <summary>Writes a document as front matter followed by the body.</summary>
public static class FrontMatterWriter
{
    private static readonly ISerializer Serializer = new SerializerBuilder().WithQuotingNecessaryStrings().Build();

    /// <summary>Writes a document.</summary>
    /// <param name="document">The document. <c>Values</c> is what is written; <c>Body</c> follows the closing delimiter.</param>
    /// <returns>The file text; just the body when there are no values.</returns>
    public static string Write(FrontMatterDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document.Values.Count == 0
            ? document.Body
            : $"---\n{Serializer.Serialize(Normalize(document.Values))}---\n{document.Body}";
    }

    private static object? Normalize(object? value) =>
        value switch
        {
            DateTimeOffset date => date.ToString("o", CultureInfo.InvariantCulture),
            string text => text,
            IEnumerable<KeyValuePair<string, object?>> map => map.ToDictionary(
                p => p.Key,
                p => Normalize(p.Value),
                StringComparer.Ordinal
            ),
            IEnumerable list => list.Cast<object?>().Select(Normalize).ToList(),
            _ => value,
        };
}
