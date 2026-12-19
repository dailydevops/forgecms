namespace NetEvolve.ForgeCMS.Admin.Content;

/// <summary>The publishing state of an item as the admin shows it, derived from the item alone (no extra read).</summary>
internal enum ContentState
{
    Draft,
    InReview,
    Scheduled,
    Published,
}
