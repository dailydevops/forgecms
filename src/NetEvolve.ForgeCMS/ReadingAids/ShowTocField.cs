namespace NetEvolve.ForgeCMS.ReadingAids;

/// <summary>The value of <c>showToc</c>.</summary>
/// <param name="Show">Whether the table of contents is asked for.</param>
/// <param name="Invalid">Whether the key is present with a value that is not <c>true</c> or <c>false</c>.</param>
internal readonly record struct ShowTocField(bool Show, bool Invalid);
