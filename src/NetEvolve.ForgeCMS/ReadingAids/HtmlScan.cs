namespace NetEvolve.ForgeCMS.ReadingAids;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>What one pass over a rendered HTML fragment found: the headings for the table of contents and the words.</summary>
/// <param name="Headings">The headings of the levels 2 to 4 with a safe id and a text, in document order, at most <see cref="RenderedHtml.MaxEntries"/>.</param>
/// <param name="WordCount">The number of words of the rendered text, code included.</param>
/// <param name="Cut">Whether a heading was left out because of the entry limit, or a heading text was cut.</param>
internal sealed record HtmlScan(IReadOnlyList<TocEntry> Headings, int WordCount, bool Cut);
