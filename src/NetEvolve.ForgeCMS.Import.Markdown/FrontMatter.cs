namespace NetEvolve.ForgeCMS.Import.Markdown;

using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

/// <summary>Splits a Markdown file into YAML front matter and body. Aliases are never expanded, and the size of the result is capped.</summary>
internal sealed class FrontMatter
{
    private const int MaxNodes = 2_000;
    private const int MaxDepth = 16;

    private FrontMatter(Dictionary<string, object?> values, string body, int bodyStartLine)
    {
        Values = values;
        Body = body;
        BodyStartLine = bodyStartLine;
    }

    public Dictionary<string, object?> Values { get; }

    public string Body { get; }

    /// <summary>Gets the 1-based line of the file on which <see cref="Body"/> starts.</summary>
    public int BodyStartLine { get; }

    /// <summary>Parses a file.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The parsed file.</returns>
    /// <exception cref="FormatException">The front matter is not usable; the message is safe to show.</exception>
    public static FrontMatter Parse(string text)
    {
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        var lines = text.Split('\n');
        if (lines[0].TrimEnd() == "+++")
        {
            throw new FormatException("TOML front matter is not supported.");
        }

        if (lines[0].TrimEnd() != "---")
        {
            return new([], text, 1);
        }

        var close = Array.FindIndex(lines, 1, l => l.TrimEnd() is "---" or "...");
        if (close < 0)
        {
            throw new FormatException("The front matter is not closed by a '---' line.");
        }

        var yaml = string.Join('\n', lines[1..close]);
        var body = string.Join('\n', lines[(close + 1)..]);
        return new(ParseYaml(yaml), body, close + 2);
    }

    private static Dictionary<string, object?> ParseYaml(string yaml)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return values;
        }

        YamlStream stream = new();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException)
        {
            throw new FormatException("The front matter is not valid YAML.");
        }

        if (stream.Documents.Count == 0)
        {
            return values;
        }

        if (stream.Documents[0].RootNode is not YamlMappingNode map)
        {
            throw new FormatException("The front matter is not a mapping.");
        }

        var nodes = 0;
        foreach (var (key, value) in map.Children)
        {
            if (key is YamlScalarNode { Value: { Length: > 0 } name })
            {
                values[name] = Convert(value, 0, ref nodes);
            }
        }

        return values;
    }

    // Aliases point to the same node, so a hostile document can describe a huge tree in a few bytes; the node cap stops the walk.
    private static object? Convert(YamlNode node, int depth, ref int nodes)
    {
        if (++nodes > MaxNodes || depth > MaxDepth)
        {
            throw new FormatException("The front matter is too complex.");
        }

        switch (node)
        {
            case YamlScalarNode scalar:
                return scalar.Style == ScalarStyle.Plain && scalar.Value is "~" or "null" ? null : scalar.Value;
            case YamlSequenceNode sequence:
                var list = new List<object?>();
                foreach (var child in sequence.Children)
                {
                    list.Add(Convert(child, depth + 1, ref nodes));
                }

                return list;
            case YamlMappingNode mapping:
                var dictionary = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var (key, value) in mapping.Children)
                {
                    if (key is YamlScalarNode { Value: not null } k)
                    {
                        dictionary[k.Value] = Convert(value, depth + 1, ref nodes);
                    }
                }

                return dictionary;
            default:
                return null;
        }
    }
}
