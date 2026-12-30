namespace NetEvolve.ForgeCMS.ReadingAids;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// The members of one collection in one language in reading order (the collection's sort field, ascending), the
/// position of each and the series. Built once and dropped on the next change; read only.
/// </summary>
internal sealed class CollectionSnapshot
{
    private readonly Dictionary<ContentPath, int> _positions;
    private readonly Dictionary<string, CollectionMember[]> _series;

    private CollectionSnapshot(
        bool exceedsLimit,
        IReadOnlyList<CollectionMember> members,
        Dictionary<ContentPath, int> positions,
        Dictionary<string, CollectionMember[]> series
    )
    {
        ExceedsLimit = exceedsLimit;
        Members = members;
        _positions = positions;
        _series = series;
    }

    /// <summary>Gets a value indicating whether the collection has more posts than <see cref="ReadingAidLimits.MaxPostsPerCollection"/>; then there are no members.</summary>
    internal bool ExceedsLimit { get; }

    /// <summary>Gets the members in reading order.</summary>
    internal IReadOnlyList<CollectionMember> Members { get; }

    internal static CollectionSnapshot TooLarge { get; } = new(true, [], [], new(StringComparer.OrdinalIgnoreCase));

    internal static CollectionSnapshot Of(IReadOnlyList<CollectionMember> members)
    {
        var positions = new Dictionary<ContentPath, int>(members.Count);
        for (var i = 0; i < members.Count; i++)
        {
            positions[members[i].Path] = i;
        }

        var series = members
            .Where(m => m.Series is not null)
            .GroupBy(m => m.Series!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderBy(m => m.SeriesOrder is null)
                        .ThenBy(m => m.SeriesOrder)
                        .ThenBy(m => m.Date is null)
                        .ThenBy(m => m.Date)
                        .ThenBy(m => m.Path.Value, StringComparer.Ordinal)
                        .ToArray(),
                StringComparer.OrdinalIgnoreCase
            );
        return new(false, members, positions, series);
    }

    /// <summary>Gets the position of a post in reading order, or -1 when it is no member (it is not publicly listed).</summary>
    internal int PositionOf(ContentPath path) => _positions.TryGetValue(path, out var position) ? position : -1;

    /// <summary>Gets a member by path, or <see langword="null"/> when the post is no member.</summary>
    internal CollectionMember? MemberOf(ContentPath path) =>
        _positions.TryGetValue(path, out var position) ? Members[position] : null;

    /// <summary>Gets the members of a series in series order; empty for an unknown name.</summary>
    internal IReadOnlyList<CollectionMember> SeriesOf(string name) => _series.TryGetValue(name, out var m) ? m : [];
}
