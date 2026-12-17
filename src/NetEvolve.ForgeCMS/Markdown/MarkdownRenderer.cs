namespace NetEvolve.ForgeCMS.Markdown;

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

/// <summary>Renders Markdown with one reused Markdig pipeline and caches fragments per content version.</summary>
internal sealed partial class MarkdownRenderer : IMarkdownRenderer
{
    private const string NeutralizedTarget = "#";

    private readonly HybridCache _cache;
    private readonly bool _disableHtml;
    private readonly MarkdownPipeline _pipeline;

    public MarkdownRenderer(
        HybridCache cache,
        IOptions<ForgeCmsOptions> options,
        IEnumerable<IMarkdownPipelineConfigurator> configurators
    )
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configurators);

        _cache = cache;
        _disableHtml = options.Value.DisableHtml;

        var builder = new MarkdownPipelineBuilder().UseAdvancedExtensions();
        if (_disableHtml)
        {
            _ = builder.DisableHtml();
        }

        foreach (var configurator in configurators)
        {
            configurator.Configure(builder);
        }

        _pipeline = builder.Build();
    }

    public ValueTask<string> RenderAsync(ContentItem item, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(item);

        // Without a version there is no stable key, so the fragment is rendered uncached.
        if (item.Version is not { } version)
        {
            return RenderAsync(item.Body, cancellationToken);
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(item.Id.ToString() + version.Value)));
        var key = $"forge:md2:{(_disableHtml ? "h1" : "h0")}:{hash}";

        return _cache.GetOrCreateAsync(
            key,
            (Renderer: this, item.Body),
            static (state, _) => new ValueTask<string>(state.Renderer.Render(state.Body)),
            tags: [$"forge:md:{item.Id}"],
            cancellationToken: cancellationToken
        );
    }

    public ValueTask<string> RenderAsync(string markdown, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<string>(Render(markdown));
    }

    private string Render(string markdown)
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

        return document.ToHtml(_pipeline);
    }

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
