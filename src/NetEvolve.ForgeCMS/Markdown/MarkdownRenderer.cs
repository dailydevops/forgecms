namespace NetEvolve.ForgeCMS.Markdown;

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Telemetry;

/// <summary>Renders Markdown with one reused Markdig pipeline and caches fragments per content version.</summary>
internal sealed partial class MarkdownRenderer : IMarkdownRenderer
{
    private const string NeutralizedTarget = "#";

    private readonly HybridCache _cache;
    private readonly bool _disableHtml;
    private readonly MarkdownPipeline _pipeline;
    private readonly IContentDiagnosticsSink? _sink;
    private readonly ILogger<MarkdownRenderer>? _logger;
    private readonly ForgeCmsMeters? _meters;
    private readonly ForgeCmsActivities? _activities;

    public MarkdownRenderer(
        HybridCache cache,
        IOptions<ForgeCmsOptions> options,
        IEnumerable<IMarkdownPipelineConfigurator> configurators
    )
        : this(cache, options, configurators, null, null, null) { }

    // The constructor with the most resolvable parameters is the one the container picks.
    public MarkdownRenderer(
        HybridCache cache,
        IOptions<ForgeCmsOptions> options,
        IEnumerable<IMarkdownPipelineConfigurator> configurators,
        IContentDiagnosticsSink? sink,
        ILogger<MarkdownRenderer>? logger,
        ForgeCmsMeters? meters = null,
        ForgeCmsActivities? activities = null
    )
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configurators);

        _cache = cache;
        _disableHtml = options.Value.DisableHtml;
        _sink = sink;
        _logger = logger;
        _meters = meters;
        _activities = activities;

        var builder = MarkdownPipelines.CreateBuilder(_disableHtml);
        foreach (var configurator in configurators)
        {
            configurator.Configure(builder);
        }

        _pipeline = builder.Build();
    }

    public async ValueTask<string> RenderAsync(ContentItem item, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(item);

        // Without a version there is no stable key, so the fragment is rendered uncached.
        if (item.Version is not { } version)
        {
            return Tracked(Render(item.Body, item.Path.Value));
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(item.Id.ToString() + version.Value)));
        var key = $"forge:md2:{(_disableHtml ? "h1" : "h0")}:{hash}";

        try
        {
            return await _cache
                .GetOrCreateAsync(
                    key,
                    (Renderer: this, item.Body, Path: item.Path.Value, Parent: Activity.Current),
                    static (state, _) =>
                    {
                        // The factory may run detached from the caller's context; the span is still a child of the caller's activity.
                        Activity.Current = state.Parent;
                        var (html, temporary) = state.Renderer.Render(state.Body, state.Path);
                        return temporary ? throw RenderCacheability.Uncacheable(html) : new ValueTask<string>(html);
                    },
                    tags: [$"forge:md:{item.Id}"],
                    cancellationToken: cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (RenderCacheability.UncacheableValue(ex) is string temporary)
        {
            RenderCacheability.Forbid();
            return temporary;
        }
    }

    public ValueTask<string> RenderAsync(string markdown, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<string>(Tracked(Render(markdown)));
    }

    private static string Tracked((string Html, bool Temporary) rendered)
    {
        if (rendered.Temporary)
        {
            RenderCacheability.Forbid();
        }

        return rendered.Html;
    }

    // With a path, the unknown directives of the document replace those of the last rendering of that file.
    private (string Html, bool Temporary) Render(string markdown, string? path = null)
    {
        var started = _meters?.BeginMarkdown() ?? 0;
        var activity = _activities?.Start(ForgeCmsActivities.Spans.MarkdownParse);
        (string Html, bool Temporary) rendered;
        try
        {
            rendered = RenderCore(markdown, path);
        }
        catch (Exception ex)
        {
            // A cancellation is not a failure.
            _activities?.Stop(activity, error: ex is not OperationCanceledException);
            throw;
        }

        _meters?.EndMarkdown(started);
        _activities?.Stop(activity);
        return rendered;
    }

    private (string Html, bool Temporary) RenderCore(string markdown, string? path)
    {
        var document = Markdown.Parse(markdown, _pipeline);
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (!IsAllowed(link.Url))
            {
                link.Url = NeutralizedTarget;
            }
        }

        foreach (var auto in document.Descendants<AutolinkInline>())
        {
            if (!IsAllowed(auto.Url))
            {
                auto.Url = NeutralizedTarget;
            }
        }

        // A placeholder written by hand must never look like one the directive renderer wrote.
        foreach (var inline in document.Descendants<HtmlInline>())
        {
            inline.Tag = NeutralizePlaceholders(inline.Tag);
        }

        foreach (var block in document.Descendants<HtmlBlock>())
        {
            var lines = block.Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines.Lines[i];
                var text = line.Slice.ToString();
                var neutral = NeutralizePlaceholders(text);
                if (!ReferenceEquals(text, neutral))
                {
                    line.Slice = new StringSlice(neutral);
                    lines.Lines[i] = line;
                }
            }
        }

        var html = document.ToHtml(_pipeline);
        if (path is not null)
        {
            Report(path, document);
        }

        return (html, document.GetData(RenderCacheability.DocumentKey) is true);
    }

    private void Report(string path, MarkdownDocument document)
    {
        if (_sink is null)
        {
            return;
        }

        try
        {
            _sink.ReplaceForSource(
                "core.markdown",
                path,
                [
                    .. DirectiveRenderer
                        .UnknownOf(document)
                        .Select(u => new ContentDiagnosticEntry(
                            ContentDiagnosticSeverity.Warning,
                            ContentDiagnosticCodes.UnknownDirective,
                            path,
                            null,
                            null,
                            $"The directive '{u.Name}' is unknown and rendered as plain text (line {u.Line + 1} of the content)."
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("name", u.Name),
                                ("line", (u.Line + 1).ToString(CultureInfo.InvariantCulture))
                            ),
                        }),
                ]
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Reporting must never fail the rendering.
            if (_logger is not null)
            {
                LogReportFailed(_logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Markdown warnings could not be recorded.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);

    private static string NeutralizePlaceholders(string html) =>
        html.Contains("forge-directive", StringComparison.OrdinalIgnoreCase)
            ? DirectiveTag().Replace(html, "&lt;")
            : html;

    [GeneratedRegex("<(?=/?forge-directive)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DirectiveTag();

    // Allows http, https, mailto and relative targets. Whitespace and control characters are
    // stripped first because browsers ignore them inside a scheme ("java\tscript:").
    private static bool IsAllowed(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return true;
        }

        var cleaned = string.Concat(url.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)));
        var end = cleaned.AsSpan().IndexOfAny(":/?#");
        if (end < 0 || cleaned[end] != ':')
        {
            return true;
        }

        var scheme = cleaned.AsSpan(0, end);
        return scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
            || scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
            || scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase);
    }
}
