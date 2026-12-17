namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The request path prefixes that ForgeCMS never renders: the fixed list plus the host's own.</summary>
internal sealed partial class ReservedPathPolicy
{
    /// <summary>The most host prefixes that are accepted; further entries are ignored with a warning.</summary>
    internal const int MaxPrefixes = 64;

    public ReservedPathPolicy(IOptions<ForgeCmsOptions> options, ILogger<ReservedPathPolicy> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        var prefixes = new List<string>();
        foreach (var entry in options.Value.ReservedPrefixes)
        {
            if (prefixes.Count < MaxPrefixes && IsValidPrefix(entry))
            {
                prefixes.Add(entry);
            }
            else
            {
                LogInvalidPrefix(logger, LogText.Clean(entry));
            }
        }

        Set = new ReservedPrefixSet(prefixes);
    }

    /// <summary>Gets the validated set (fixed and host prefixes); the same instance is registered for the route indexes.</summary>
    internal ReservedPrefixSet Set { get; }

    /// <summary>Checks whether a path equals a reserved prefix or lies below it (per segment, ignoring case).</summary>
    internal bool IsReserved(string path) => Set.IsReserved(path);

    private static bool IsValidPrefix(string? entry) =>
        RequestPaths.IsAcceptable(entry)
        && entry.Length > 1
        && entry[^1] != '/'
        && !entry.Contains("//", StringComparison.Ordinal)
        && entry.AsSpan().IndexOfAny('?', '#') < 0;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The reserved prefix '{Prefix}' is ignored: it must start with '/', must not be the root, must not end with '/', contain '//', '?' or '#', and at most 64 prefixes are accepted."
    )]
    private static partial void LogInvalidPrefix(ILogger logger, string prefix);
}
