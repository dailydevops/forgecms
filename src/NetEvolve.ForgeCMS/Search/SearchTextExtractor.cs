namespace NetEvolve.ForgeCMS.Search;

using System.Text;
using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using NetEvolve.ForgeCMS.Markdown;
using NetEvolve.ForgeCMS.Markdown.Directives;

/// <summary>
/// Plain text for the search index, from a bounded walk of the Markdown tree. Prose, fenced and indented code blocks and
/// inline code are text (fence markers and the language tag are not); raw HTML, directives and custom containers, front
/// matter and link targets are not. The pipeline comes from the factory the renderer uses, with the directive leaf
/// parser added, so the parse matches the rendering. Raw HTML is always parsed (never shown as text) and then skipped.
/// The walk is iterative; input that Markdig finds too deeply nested throws <see cref="ArgumentException"/>, which the
/// caller reports as an item that cannot be indexed.
/// </summary>
internal static class SearchTextExtractor
{
    private static readonly MarkdownPipeline Pipeline = Create();

    private static MarkdownPipeline Create()
    {
        // Front matter never reaches the index; a leading block that looks like one is dropped here as well.
        var builder = MarkdownPipelines.CreateBuilder(disableHtml: false).UseYamlFrontMatter();
        builder.BlockParsers.Insert(0, new DirectiveLeafParser());
        return builder.Build();
    }

    /// <summary>Extracts the text, at most <paramref name="maxLength"/> characters.</summary>
    /// <param name="markdown">The Markdown body.</param>
    /// <param name="maxLength">The longest text; the rest is dropped, never inside a surrogate pair.</param>
    /// <param name="cut">Whether text was dropped.</param>
    /// <returns>The plain text.</returns>
    internal static string Extract(string markdown, int maxLength, out bool cut)
    {
        var text = new StringBuilder();
        var stack = new Stack<MarkdownObject>();
        stack.Push(Markdig.Markdown.Parse(markdown, Pipeline));
        cut = false;

        while (stack.Count > 0 && !cut)
        {
            switch (stack.Pop())
            {
                case CustomContainer or HtmlBlock or HtmlInline or Markdig.Extensions.Yaml.YamlFrontMatterBlock:
                    break;
                case CodeBlock code:
                    Append(text, code.Lines.ToString(), maxLength, ref cut);
                    Append(text, "\n", maxLength, ref cut);
                    break;
                case LeafBlock { Inline: { } inline }:
                    stack.Push(new BlockEnd());
                    stack.Push(inline);
                    break;
                case ContainerBlock container:
                    for (var i = container.Count - 1; i >= 0; i--)
                    {
                        stack.Push(container[i]);
                    }

                    break;
                case LiteralInline literal:
                    Append(text, literal.Content.ToString(), maxLength, ref cut);
                    break;
                case CodeInline code:
                    Append(text, code.Content, maxLength, ref cut);
                    Append(text, " ", maxLength, ref cut);
                    break;
                case LineBreakInline:
                    Append(text, " ", maxLength, ref cut);
                    break;
                case BlockEnd:
                    Append(text, "\n", maxLength, ref cut);
                    break;
                case ContainerInline container:
                    var children = new List<Inline>();
                    for (var child = container.FirstChild; child is not null; child = child.NextSibling)
                    {
                        children.Add(child);
                    }

                    for (var i = children.Count - 1; i >= 0; i--)
                    {
                        stack.Push(children[i]);
                    }

                    break;
                default:
                    break;
            }
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, string value, int max, ref bool cut)
    {
        var room = max - text.Length;
        if (value.Length <= room)
        {
            _ = text.Append(value);
            return;
        }

        cut = true;
        if (room > 0)
        {
            var take = char.IsHighSurrogate(value[room - 1]) ? room - 1 : room;
            _ = text.Append(value, 0, take);
        }
    }

    // Marks the end of a block of inlines, so two paragraphs do not run together.
    private sealed class BlockEnd : MarkdownObject;
}
