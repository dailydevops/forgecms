namespace NetEvolve.ForgeCMS.Diagnostics;

/// <summary>One reference found in raw HTML: the element, the attribute, the value and the offset of the tag start.</summary>
internal readonly record struct RawHtmlReference(string Element, string Attribute, string Value, int Offset);
