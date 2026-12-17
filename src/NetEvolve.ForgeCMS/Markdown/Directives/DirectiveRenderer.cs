namespace NetEvolve.ForgeCMS.Markdown.Directives;

using System.Net;
using System.Text;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Microsoft.Extensions.Logging;

/// <summary>
/// Renders every custom container: known directives as a placeholder element, anything else as plain text.
/// One instance serves one rendering run, so the warning for an unknown name is logged once per document.
/// </summary>
internal sealed partial class DirectiveRenderer(DirectiveRegistry registry, ILogger logger)
    : HtmlObjectRenderer<CustomContainer>
{
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private MarkdownDocument? _document;

    protected override void Write(HtmlRenderer renderer, CustomContainer obj)
    {
        // The renderer instance may be reused for the next document; a new document starts a new warning budget.
        var document = RootOf(obj);
        if (!ReferenceEquals(_document, document))
        {
            _document = document;
            _warned.Clear();
        }

        var name = obj.Info ?? string.Empty;
        var properties = obj.TryGetAttributes()?.Properties;
        if (registry.Contains(name))
        {
            WritePlaceholder(renderer, obj, name, properties);
            return;
        }

        if (DirectiveSyntax.IsValidName(name) && _warned.Add(name))
        {
            LogUnknownDirective(logger, name);
            Note(document, name, obj.Line);
        }

        WriteAsText(renderer, obj, name, properties);
    }

    /// <summary>The key under which the unknown directives of a document are kept on the <see cref="MarkdownDocument"/>.</summary>
    private static readonly object UnknownKey = new();

    /// <summary>Gets the unknown directive names of a rendered document with their 0-based line in the body, first use only.</summary>
    internal static IReadOnlyList<(string Name, int Line)> UnknownOf(MarkdownDocument document) =>
        document.GetData(UnknownKey) as List<(string, int)> ?? [];

    private static void Note(MarkdownDocument? document, string name, int line)
    {
        if (document is null)
        {
            return;
        }

        if (document.GetData(UnknownKey) is not List<(string, int)> list)
        {
            list = [];
            document.SetData(UnknownKey, list);
        }

        list.Add((name, line));
    }

    private static MarkdownDocument? RootOf(Block block)
    {
        while (block.Parent is { } parent)
        {
            block = parent;
        }

        return block as MarkdownDocument;
    }

    private static void WritePlaceholder(
        HtmlRenderer renderer,
        CustomContainer obj,
        string name,
        List<KeyValuePair<string, string?>>? properties
    )
    {
        _ = renderer.EnsureLine().Write('<').Write(DirectiveSyntax.Tag).Write(" name=\"").Write(name).Write('"');
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in properties ?? [])
        {
            if (DirectiveSyntax.IsValidAttributeName(key) && seen.Add(key))
            {
                _ = renderer
                    .Write(' ')
                    .Write(DirectiveSyntax.AttributePrefix)
                    .Write(key)
                    .Write("=\"")
                    .Write(WebUtility.HtmlEncode(value ?? string.Empty))
                    .Write('"');
            }
        }

        _ = renderer.Write('>');
        renderer.WriteChildren(obj);
        _ = renderer.Write("</").Write(DirectiveSyntax.Tag).WriteLine(">");
    }

    // Reconstructs the opening (and closing) fence from the parsed block and renders it HTML-encoded.
    private static void WriteAsText(
        HtmlRenderer renderer,
        CustomContainer obj,
        string name,
        List<KeyValuePair<string, string?>>? properties
    )
    {
        var opening = new StringBuilder().Append(':', obj.OpeningFencedCharCount).Append(name);
        if (properties is { Count: > 0 })
        {
            _ = opening.Append('{').AppendJoin(' ', properties.Select(p => $"{p.Key}=\"{p.Value}\"")).Append('}');
        }

        WriteLineOfText(renderer, opening.ToString());
        renderer.WriteChildren(obj);
        if (obj.ClosingFencedCharCount > 0)
        {
            WriteLineOfText(renderer, new string(':', obj.ClosingFencedCharCount));
        }
    }

    private static void WriteLineOfText(HtmlRenderer renderer, string text) =>
        renderer.EnsureLine().Write("<p>").WriteEscape(text).WriteLine("</p>");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unknown Markdown directive '{Name}' rendered as plain text.")]
    private static partial void LogUnknownDirective(ILogger logger, string name);
}
