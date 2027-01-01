namespace NetEvolve.ForgeCMS.PostgreSql.Notifications;

using System.Text.Json;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>The payload of a cache notification: which instance sent it and which change it reports.</summary>
/// <param name="Origin">The sending instance.</param>
/// <param name="Type">The kind of subject: <c>c</c> content, <c>a</c> asset, <c>s</c> site configuration.</param>
/// <param name="Id">The subject identifier; empty for the site configuration.</param>
/// <param name="Path">The subject path; empty for the site configuration.</param>
/// <param name="Kind">The <see cref="ChangeKind"/>.</param>
/// <param name="Version">The new version token, or <see langword="null"/>.</param>
internal sealed record CacheNotification(
    Guid Origin,
    string Type,
    string Id,
    string Path,
    ChangeKind Kind,
    string? Version
)
{
    /// <summary>The channel all instances listen on.</summary>
    internal const string Channel = "forgecms_cache";

    internal string ToJson() => JsonSerializer.Serialize(this);

    internal static CacheNotification? TryParse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<CacheNotification>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The event the local handlers (and with them the page cache invalidation) know how to react to. A payload that does
    // not parse into one makes the caller clear everything, which is always safe.
    internal IEvent? ToEvent(string eventId)
    {
        try
        {
            return Type switch
            {
                "c" => new ContentChanged
                {
                    Id = eventId,
                    ContentId = new ContentId(Guid.Parse(Id)),
                    Path = new ContentPath(Path),
                    Kind = Kind,
                    Version = Version is null ? null : new ContentVersion(Version),
                    IsReplayed = true,
                },
                "a" => new AssetChanged
                {
                    Id = eventId,
                    AssetId = new AssetId(Guid.Parse(Id)),
                    Path = new AssetPath(Path),
                    Kind = Kind,
                    Version = Version is null ? null : new AssetVersion(Version),
                    IsReplayed = true,
                },
                _ => null,
            };
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return null;
        }
    }
}
