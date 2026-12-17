namespace NetEvolve.ForgeCMS.Markdown.Directives;

using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.GenericAttributes;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers.Html;

/// <summary>Parses the leaf form <c>::name{attr="value"}</c> into a childless <see cref="CustomContainer"/> with two fence characters.</summary>
internal sealed class DirectiveLeafParser : BlockParser
{
    internal const int LeafFenceCount = 2;

    public DirectiveLeafParser() => OpeningCharacters = [':'];

    public override BlockState TryOpen(BlockProcessor processor)
    {
        if (processor.IsCodeIndent)
        {
            return BlockState.None;
        }

        var line = processor.Line;
        if (line.PeekChar(0) != ':' || line.PeekChar(1) != ':' || line.PeekChar(2) == ':')
        {
            return BlockState.None;
        }

        var start = line.Start;
        line.Start += LeafFenceCount;
        var nameStart = line.Start;
        while (line.CurrentChar.IsAlphaNumeric() || line.CurrentChar == '-')
        {
            _ = line.NextChar();
        }

        var name = line.Text.Substring(nameStart, line.Start - nameStart);
        HtmlAttributes? attributes = null;
        if (
            !DirectiveSyntax.IsValidName(name)
            || (line.CurrentChar == '{' && !GenericAttributesParser.TryParse(ref line, out attributes))
        )
        {
            return BlockState.None;
        }

        _ = line.TrimStart();
        if (!line.IsEmpty)
        {
            return BlockState.None;
        }

        var block = new CustomContainer(this)
        {
            Info = name,
            OpeningFencedCharCount = LeafFenceCount,
            Column = processor.Column,
            Span = new Markdig.Syntax.SourceSpan(start, processor.Line.End),
        };
        if (attributes is not null)
        {
            block.SetAttributes(attributes);
        }

        processor.NewBlocks.Push(block);
        return BlockState.BreakDiscard;
    }
}
