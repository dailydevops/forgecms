namespace NetEvolve.ForgeCMS.Import.WordPress;

/// <summary>The relevant content of a WXR export.</summary>
internal sealed record WxrDocument(IReadOnlyList<WxrItem> Items, IReadOnlyDictionary<string, string> Authors);
