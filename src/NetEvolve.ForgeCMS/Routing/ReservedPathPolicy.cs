namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>The request path prefixes that ForgeCMS never renders: the fixed list plus the host's own.</summary>
internal sealed partial class ReservedPathPolicy
{
    private static readonly string[] Fixed = ["/media", "/_framework", "/_content", "/_blazor", "/_forgecms"];

    private readonly string[] _prefixes;

    public ReservedPathPolicy(IOptions<ForgeCmsOptions> options, ILogger<ReservedPathPolicy> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        var prefixes = new List<string>(Fixed);
        foreach (var entry in options.Value.ReservedPrefixes)
        {
            if (IsValidPrefix(entry))
            {
                prefixes.Add(entry);
            }
            else
            {
                LogInvalidPrefix(logger, LogText.Clean(entry));
            }
        }

        _prefixes = [.. prefixes];
    }

    /// <summary>Checks whether a path equals a reserved prefix or lies below it (per segment, ignoring case).</summary>
    internal bool IsReserved(string path)
    {
        foreach (var prefix in _prefixes)
        {
            if (
                path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (path.Length == prefix.Length || path[prefix.Length] == '/')
            )
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsValidPrefix(string? entry) =>
        RequestPaths.IsAcceptable(entry) && entry.Length > 1 && entry[^1] != '/';

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The reserved prefix '{Prefix}' is ignored: it must start with '/', must not be the root and must not end with '/'."
    )]
    private static partial void LogInvalidPrefix(ILogger logger, string prefix);
}
