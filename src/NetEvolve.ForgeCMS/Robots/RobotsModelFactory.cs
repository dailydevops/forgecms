namespace NetEvolve.ForgeCMS.Robots;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Builds the model of <c>/robots.txt</c>: the rules the plugins contributed, checked, merged and limited, and the sitemap address. Plugins hand over
/// data; nothing they give is written unchecked. Plugins are read in the order of their names (ordinal), then in registration order; the groups of one
/// user agent (ignoring case) become one group in which every rule stands once. What is not valid or exceeds a limit is left out, logged and reported.
/// With at most 20 groups, 100 rules, 64 and 200 characters and a sitemap address of at most 2,048 characters the file stays far below 32 KiB, and
/// every crawler reads at least 500 KiB (RFC 9309, section 2.5), so no size check is needed beyond these limits.
/// </summary>
internal static partial class RobotsModelFactory
{
    internal const string Address = "/robots.txt";
    internal const string DiagnosticsOwner = "core.robots";
    internal const int MaxAgentLength = 64;
    internal const int MaxPathLength = 200;
    internal const int MaxRulesPerGroup = 50;
    internal const int MaxRules = 100;
    internal const int MaxGroups = 20;

    // Entries per build; the collector has its own bounds, this keeps one plugin from filling it.
    private const int MaxEntries = 50;

    internal static ValueTask<ForgeModel> CreateAsync(IServiceProvider services, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var site = services.GetRequiredService<ISiteConfigurationProvider>().Current;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("NetEvolve.ForgeCMS.Robots");
        var merge = new Merge();
        foreach (
            var registration in services
                .GetServices<ForgePluginRegistration>()
                .OrderBy(r => r.Name, StringComparer.Ordinal)
        )
        {
            foreach (var group in registration.RobotsGroups)
            {
                merge.Add(registration.Name, group);
            }
        }

        Report(services.GetService<IContentDiagnosticsSink>(), logger, merge);
        var model = new RobotsModel(
            [.. merge.Groups.Select(g => new RobotsGroup(g.Agent, g.Rules))],
            Sitemap(site, logger)
        );
        return ValueTask.FromResult<ForgeModel>(model);
    }

    internal static bool IsValidAgent(string? agent) =>
        agent is { Length: > 0 and <= MaxAgentLength }
        && agent.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '*' or '-');

    internal static bool IsValidPath(string? path) =>
        path is { Length: > 0 and <= MaxPathLength }
        && path[0] is '/' or '*'
        && path.All(static c => c is >= '\u0021' and <= '\u007E' && c != '#');

    // Absolute from the configuration, never from the request. A base path stays: the file is valid at the host root only (see the documentation).
    private static Uri? Sitemap(SiteConfiguration site, ILogger logger)
    {
        var url = FeedAddresses.Absolute(site, "/sitemap.xml");
        if (
            url is not { Length: <= SitemapLimits.MaxAddressLength }
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !uri.AbsoluteUri.All(static c => c is >= '\u0021' and <= '\u007E')
        )
        {
            LogNoSitemap(logger, SitemapLimits.MaxAddressLength);
            return null;
        }

        return uri;
    }

    private static void Report(IContentDiagnosticsSink? sink, ILogger logger, Merge merge)
    {
        if (merge.Invalid.Count > 0)
        {
            LogInvalid(logger, merge.Invalid.Count, merge.Invalid[0].Plugin, merge.Invalid[0].Reason);
        }

        foreach (var limit in merge.Truncated)
        {
            LogTruncated(logger, limit);
        }

        if (sink is null)
        {
            return;
        }

        List<ContentDiagnosticEntry> entries =
        [
            .. merge
                .Invalid.Take(MaxEntries)
                .Select(i => new ContentDiagnosticEntry(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.RobotsRuleInvalid,
                    Address,
                    null,
                    null,
                    $"The plugin '{i.Plugin}' contributed a robots.txt entry that is not valid ({i.Reason}); it is left out."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("plugin", i.Plugin), ("reason", i.Reason)),
                }),
            .. merge.Truncated.Select(limit => new ContentDiagnosticEntry(
                ContentDiagnosticSeverity.Warning,
                ContentDiagnosticCodes.RobotsRulesTruncated,
                Address,
                null,
                null,
                $"Plugins contributed more robots.txt entries than the limit of {limit} allows; the surplus is left out."
            )
            {
                Arguments = ContentDiagnosticArguments.Of(
                    ("limit", limit.ToString(System.Globalization.CultureInfo.InvariantCulture))
                ),
            }),
        ];

        // Replaced on every build, so the entries go when the plugins are fixed.
        sink.ReplaceForSource(DiagnosticsOwner, Address, entries);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "{Count} robots.txt entries from plugins are not valid and left out; the first is from the plugin '{Plugin}' ({Reason})."
    )]
    private static partial void LogInvalid(ILogger logger, int count, string plugin, string reason);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Plugins contributed more robots.txt entries than the limit of {Limit} allows; the surplus is left out."
    )]
    private static partial void LogTruncated(ILogger logger, int limit);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The robots.txt names no sitemap: its address is not printable ASCII or is longer than {Max} characters."
    )]
    private static partial void LogNoSitemap(ILogger logger, int max);

    private sealed class MergedGroup(string agent)
    {
        internal string Agent { get; } = agent;

        internal List<RobotsRule> Rules { get; } = [];
    }

    /// <summary>Collects the valid rules of all plugins; the limits are applied while collecting.</summary>
    private sealed class Merge
    {
        private readonly Dictionary<string, MergedGroup> _byAgent = new(StringComparer.OrdinalIgnoreCase);
        private readonly SortedSet<int> _truncated = [];
        private int _total;

        internal List<MergedGroup> Groups { get; } = [];

        internal List<(string Plugin, string Reason)> Invalid { get; } = [];

        internal IReadOnlyCollection<int> Truncated => _truncated;

        internal void Add(string plugin, RobotsGroup group)
        {
            if (!IsValidAgent(group.UserAgent))
            {
                Invalid.Add((plugin, "robotsAgent"));
                return;
            }

            foreach (var rule in group.Rules)
            {
                var reason =
                    !Enum.IsDefined(rule.Kind) ? "robotsKind"
                    : !IsValidPath(rule.Path) ? "robotsPath"
                    : null;
                if (reason is not null)
                {
                    Invalid.Add((plugin, reason));
                    continue;
                }

                AddRule(group.UserAgent, rule);
            }
        }

        private void AddRule(string agent, RobotsRule rule)
        {
            var known = _byAgent.TryGetValue(agent, out var merged);
            if (known && merged!.Rules.Contains(rule))
            {
                return;
            }

            if (_total >= MaxRules)
            {
                _ = _truncated.Add(MaxRules);
            }
            else if (!known && Groups.Count >= MaxGroups)
            {
                _ = _truncated.Add(MaxGroups);
            }
            else if (known && merged!.Rules.Count >= MaxRulesPerGroup)
            {
                _ = _truncated.Add(MaxRulesPerGroup);
            }
            else
            {
                if (!known)
                {
                    merged = new MergedGroup(agent);
                    _byAgent[agent] = merged;
                    Groups.Add(merged);
                }

                merged!.Rules.Add(rule);
                _total++;
            }
        }
    }
}
