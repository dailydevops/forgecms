namespace NetEvolve.ForgeCMS.ReadingAids;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The aids of one page; a missing aid is <see langword="null"/> (or empty for the related posts).</summary>
/// <param name="Toc">The table of contents.</param>
/// <param name="ReadingTime">The reading time.</param>
/// <param name="Series">The series navigation.</param>
/// <param name="Navigation">Previous and next.</param>
/// <param name="Related">The paths of the related posts, best first; the page model builder turns them into cards.</param>
internal sealed record ReadingAidResult(
    PageTocModel? Toc,
    ReadingTimeModel? ReadingTime,
    SeriesNavigationModel? Series,
    PostNavigationModel? Navigation,
    IReadOnlyList<ContentPath> Related
)
{
    internal static ReadingAidResult None { get; } = new(null, null, null, null, []);
}
