namespace NetEvolve.ForgeCMS.Admin.Content;

using System.Globalization;
using Microsoft.Extensions.Localization;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Derives and shows the <see cref="ContentState"/> of an item.</summary>
internal static class ContentStates
{
    /// <summary>"In review" is <c>draft: true</c> plus <c>status: review</c>, as in the core.</summary>
    internal static bool IsInReview(ContentItem item) =>
        item.Draft
        && item.Metadata.Any(p =>
            string.Equals(p.Key, "status", StringComparison.OrdinalIgnoreCase)
            && p.Value is string text
            && string.Equals(text, "review", StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>The valid <c>publishAt</c> of the item, or <see langword="null"/> when it has none or an invalid one.</summary>
    internal static DateTimeOffset? PublishAt(ContentItem item) =>
        item.Metadata.TryGetValue("publishAt", out var raw) && PublishAtRules.TryParse(raw as string, out var at)
            ? at
            : null;

    /// <summary>The state at <paramref name="now"/>. An invalid <c>publishAt</c> hides the item like a draft, so it counts as one.</summary>
    internal static ContentState Of(ContentItem item, DateTimeOffset now)
    {
        if (item.Draft)
        {
            return IsInReview(item) ? ContentState.InReview : ContentState.Draft;
        }

        if (!item.Metadata.ContainsKey("publishAt"))
        {
            return ContentState.Published;
        }

        return PublishAt(item) switch
        {
            null => ContentState.Draft,
            { } at when at > now => ContentState.Scheduled,
            _ => ContentState.Published,
        };
    }

    internal static string Utc(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

    /// <summary>The text stored in <c>publishAt</c>: UTC to the second, a format <see cref="PublishAtRules"/> reads back.</summary>
    internal static string Stored(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>The host clock; the admin runs without one in some tests, then the system clock counts.</summary>
    internal static DateTimeOffset Now(IServiceProvider services) =>
        (services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System).GetUtcNow();

    internal static string Name(IStringLocalizer l, ContentState state) =>
        state switch
        {
            ContentState.Draft => l["Draft"],
            ContentState.InReview => l["InReview"],
            ContentState.Scheduled => l["Scheduled"],
            _ => l["Published"],
        };

    /// <summary>The state as text; a scheduled item shows its time in UTC, marked.</summary>
    internal static string Text(IStringLocalizer l, ContentItem item, DateTimeOffset now) =>
        Of(item, now) is ContentState.Scheduled
            ? l["ScheduledFor", Utc(PublishAt(item)!.Value)]
            : Name(l, Of(item, now));
}
