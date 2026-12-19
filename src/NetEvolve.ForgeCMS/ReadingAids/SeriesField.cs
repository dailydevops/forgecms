namespace NetEvolve.ForgeCMS.ReadingAids;

/// <summary>The <c>series</c> and <c>seriesOrder</c> of a post.</summary>
/// <param name="Name">The trimmed name, or <see langword="null"/> when the post is in no series (absent or invalid).</param>
/// <param name="Order">The order, or <see langword="null"/>.</param>
/// <param name="NameInvalid">Whether <c>series</c> is present but not a text of 1 to 100 characters.</param>
/// <param name="OrderInvalid">Whether <c>seriesOrder</c> is present but not an integer.</param>
internal readonly record struct SeriesField(string? Name, int? Order, bool NameInvalid, bool OrderInvalid);
