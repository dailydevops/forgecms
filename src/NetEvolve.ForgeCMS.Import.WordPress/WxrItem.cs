namespace NetEvolve.ForgeCMS.Import.WordPress;

/// <summary>One <c>item</c> of a WXR export.</summary>
internal sealed record WxrItem(
    string? PostType,
    string? Status,
    string? Name,
    string? Title,
    string? Html,
    string? DateGmt,
    string? Date,
    string? PubDate,
    string? Creator,
    string? AttachmentUrl,
    string? Id,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Tags
);
