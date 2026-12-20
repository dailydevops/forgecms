namespace ForgeCMS.ServiceDefaults;

using System.Diagnostics;
using OpenTelemetry;

/// <summary>
/// Replaces the tag <c>url.query</c> of every span by <c>[redacted]</c> before an exporter sees it. The query can hold
/// a visitor's search text. It works by tag name, so it covers every source, not only ASP.NET Core.
/// </summary>
internal sealed class RedactUrlQueryProcessor : BaseProcessor<Activity>
{
    private const string QueryTag = "url.query";

    /// <inheritdoc />
    public override void OnEnd(Activity data)
    {
        if (data?.GetTagItem(QueryTag) is not null)
        {
            _ = data.SetTag(QueryTag, "[redacted]");
        }
    }
}
