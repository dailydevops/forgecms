namespace NetEvolve.ForgeCMS.FlatFile.Content;

using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

/// <summary>Splits a Markdown file into front matter and body and parses the front matter.</summary>
public static class FrontMatterReader
{
    private const string Delimiter = "---";
    private static readonly string[] TypedKeys = ["id", "title", "date", "order", "draft"];

    /// <summary>Reads a file. The split works on spans; only the front matter block is handed to YAML.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="FrontMatterException">The front matter is invalid, not closed, or a typed key has the wrong type.</exception>
    public static FrontMatterDocument Read(ReadOnlySpan<char> text)
    {
        if (text.StartsWith("\uFEFF"))
        {
            text = text[1..];
        }

        if (!IsDelimiter(FirstLine(text, out var yamlStart)))
        {
            return new(null, null, null, null, false, Empty(), Empty(), text.ToString());
        }

        var position = yamlStart;
        while (position < text.Length)
        {
            var rest = text[position..];
            var length = rest.IndexOf('\n');
            if (IsDelimiter(length < 0 ? rest : rest[..length]))
            {
                return Parse(text[yamlStart..position].ToString(), length < 0 ? [] : rest[(length + 1)..]);
            }

            if (length < 0)
            {
                break;
            }

            position += length + 1;
        }

        throw new FrontMatterException("The front matter is not closed by a '---' line.", 1, 1);
    }

    private static ReadOnlySpan<char> FirstLine(ReadOnlySpan<char> text, out int next)
    {
        var length = text.IndexOf('\n');
        next = length < 0 ? text.Length : length + 1;
        return length < 0 ? text : text[..length];
    }

    private static bool IsDelimiter(ReadOnlySpan<char> line) => line.TrimEnd('\r').SequenceEqual(Delimiter);

    private static Dictionary<string, object?> Empty() => new(StringComparer.Ordinal);

    private static FrontMatterDocument Parse(string yaml, ReadOnlySpan<char> body)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException ex)
        {
            // The block starts on line 2 of the file, below the opening delimiter.
            throw new FrontMatterException(ex.Message, (int)ex.Start.Line + 1, (int)ex.Start.Column, ex);
        }

        var values = Empty();
        Guid? id = null;
        string? title = null;
        DateTimeOffset? date = null;
        int? order = null;
        var draft = false;
        if (stream.Documents.Count > 0)
        {
            if (stream.Documents[0].RootNode is not YamlMappingNode root)
            {
                throw Fail(stream.Documents[0].RootNode, "The front matter must be a mapping.");
            }

            foreach (var (keyNode, valueNode) in root.Children)
            {
                if (keyNode is not YamlScalarNode { Value: { } key })
                {
                    throw Fail(keyNode, "A front matter key must be a text.");
                }

                var value = ToObject(valueNode);
                values[key] = value;
                if (value is null)
                {
                    continue;
                }

                switch (key)
                {
                    case "id":
                        id = Guid.TryParse(Scalar(valueNode, key), out var guid)
                            ? guid
                            : throw Fail(valueNode, "'id' must be a GUID.");
                        break;
                    case "title":
                        title = Scalar(valueNode, key);
                        break;
                    case "date":
                        date = DateTimeOffset.TryParse(
                            Scalar(valueNode, key),
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces,
                            out var parsed
                        )
                            ? parsed
                            : throw Fail(valueNode, "'date' must be a date or a date with time.");
                        break;
                    case "order":
                        order = int.TryParse(
                            Scalar(valueNode, key),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var number
                        )
                            ? number
                            : throw Fail(valueNode, "'order' must be an integer.");
                        break;
                    case "draft":
                        draft = bool.TryParse(Scalar(valueNode, key), out var flag)
                            ? flag
                            : throw Fail(valueNode, "'draft' must be true or false.");
                        break;
                    default:
                        break;
                }
            }
        }

        var metadata = values
            .Where(p => !TypedKeys.Contains(p.Key))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        return new(id, title, date, order, draft, values, metadata, body.ToString());
    }

    private static string Scalar(YamlNode node, string key) =>
        node is YamlScalarNode { Value: { } value } ? value : throw Fail(node, $"'{key}' must be a single value.");

    private static FrontMatterException Fail(YamlNode node, string message) =>
        new(message, (int)node.Start.Line + 1, (int)node.Start.Column);

    private static object? ToObject(YamlNode node) =>
        node switch
        {
            YamlScalarNode scalar => ToScalar(scalar),
            YamlSequenceNode sequence => sequence.Children.Select(ToObject).ToList(),
            YamlMappingNode mapping => mapping.Children.ToDictionary(
                p => ((YamlScalarNode)p.Key).Value ?? string.Empty,
                p => ToObject(p.Value),
                StringComparer.Ordinal
            ),
            _ => null,
        };

    private static object? ToScalar(YamlScalarNode node)
    {
        var text = node.Value;
        if (node.Style != ScalarStyle.Plain)
        {
            return text;
        }

        if (string.IsNullOrEmpty(text) || text is "~" or "null" or "Null" or "NULL")
        {
            return null;
        }

        if (bool.TryParse(text, out var flag))
        {
            return flag;
        }

        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        return
            text.Contains('.', StringComparison.Ordinal)
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real)
            ? real
            : text;
    }
}
