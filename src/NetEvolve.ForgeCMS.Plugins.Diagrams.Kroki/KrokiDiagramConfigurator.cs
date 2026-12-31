namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

using System.Buffers;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Syntax;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

/// <summary>Replaces fenced diagram blocks by the SVG a Kroki service renders, while the Markdown is parsed (so the SVG is cached with the fragment).</summary>
internal sealed partial class KrokiDiagramConfigurator(
    KrokiOptions options,
    IHttpClientFactory httpClientFactory,
    ILogger<KrokiDiagramConfigurator> logger,
    TimeProvider time
) : IMarkdownPipelineConfigurator
{
    // The core does not cache a document that carries this data (see the Kroki section of docs/plugins.md).
    private const string DoNotCacheKey = "NetEvolve.ForgeCMS.DoNotCache";

    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    // Rendered SVGs (so the admin preview does not ask again) and, for a short while, transient failures (null, so an outage
    // does not block every request). ponytail: cleared as a whole when full; an LRU when a site has more diagrams than fit.
    private const int MaxEntries = 256;
    private const int MaxMemoChars = 8 * 1024 * 1024;

    private readonly Dictionary<string, (string? Svg, DateTimeOffset Until)> _memo = new(StringComparer.Ordinal);
    private int _memoChars;

    public void Configure(MarkdownPipelineBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.DocumentProcessed += Process;
    }

    private void Process(MarkdownDocument document)
    {
        var number = 0;
        foreach (var block in document.Descendants<FencedCodeBlock>().ToList())
        {
            if (
                block.Info is not { } info
                || !options.Languages.TryGetValue(info, out var language)
                || block.Parent is not { } parent
            )
            {
                continue;
            }

            var source = string.Concat(
                block.Lines.Lines.Take(block.Lines.Count).Select(l => l.Slice.ToString() + "\n")
            );
            var hash = Hash(language, source);
            var (rendered, transient) = Render(hash, language, source);
            if (transient)
            {
                document.SetData(DoNotCacheKey, true);
            }

            if (rendered is null)
            {
                continue;
            }

            var svg = NamespaceIds(rendered, $"kroki-{hash[..8]}-{number++}-");

            var html = new HtmlBlock(null) { Lines = new StringLineGroup(1) };
            html.Lines.Add(
                new StringSlice($"<div class=\"forge-diagram\" data-diagram=\"{language}\">\n{svg}\n</div>")
            );
            var index = parent.IndexOf(block);
            parent.RemoveAt(index);
            parent.Insert(index, html);
        }
    }

    private (string? Svg, bool Transient) Render(string hash, string language, string source)
    {
        lock (_memo)
        {
            if (_memo.TryGetValue(hash, out var known) && time.GetUtcNow() < known.Until)
            {
                return (known.Svg, known.Svg is null);
            }
        }

        var (svg, transient) = TryRender(language, source);
        if (svg is not null)
        {
            Remember(hash, svg, DateTimeOffset.MaxValue);
        }
        else if (transient)
        {
            Remember(hash, null, time.GetUtcNow() + RetryAfter);
        }

        return (svg, transient);
    }

    private void Remember(string hash, string? svg, DateTimeOffset until)
    {
        var length = svg?.Length ?? 0;
        if (length > MaxMemoChars)
        {
            return;
        }

        lock (_memo)
        {
            if (_memo.Remove(hash, out var old))
            {
                _memoChars -= old.Svg?.Length ?? 0;
            }

            if (_memo.Count >= MaxEntries || _memoChars + length > MaxMemoChars)
            {
                _memo.Clear();
                _memoChars = 0;
            }

            _memo[hash] = (svg, until);
            _memoChars += length;
        }
    }

    // ponytail: the Markdig pipeline is synchronous, so this blocks a thread per diagram that is not in the memo.
    private (string? Svg, bool Transient) TryRender(string language, string source)
    {
        try
        {
            using var cts = new CancellationTokenSource(options.Timeout);
            using var client = httpClientFactory.CreateClient(KrokiOptions.HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseWithSlash(), $"{language}/svg"))
            {
                Content = new StringContent(source, Encoding.UTF8, new MediaTypeHeaderValue("text/plain")),
            };
            using var response = client.Send(request, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                LogFailed(logger, language, $"HTTP {(int)response.StatusCode}", null);
                // A client error is about this diagram and stays; a timeout, throttling or server error passes.
                return (null, (int)response.StatusCode is 408 or 429 or >= 500);
            }

            var body = ReadBounded(response.Content, cts.Token);
            if (body is null)
            {
                LogFailed(logger, language, "the answer is larger than MaxSvgBytes", null);
                return (null, false);
            }

            var start = body.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
            var svg = start < 0 ? "" : body[start..].TrimEnd();
            var complete = svg.EndsWith("</svg>", StringComparison.OrdinalIgnoreCase);
            svg = complete ? SvgPresentationAttributes.Apply(svg) : svg;
            // Checked after the rewrite, which decodes character references.
            if (!complete || Unsafe().IsMatch(svg))
            {
                LogFailed(logger, language, "the answer is not a safe SVG", null);
                return (null, false);
            }

            return (svg, false);
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or OperationCanceledException
                        or InvalidOperationException
                        or NotSupportedException
            )
        {
            LogFailed(logger, language, ex.GetType().Name, ex);
            return (null, ex is HttpRequestException or OperationCanceledException);
        }
    }

    // The SVG is inlined, so ids of several diagrams (or fragments) on one page must not clash: every id, and the references to it, get a
    // prefix of the diagram's content hash and its position in the document. The same content always yields the same output.
    private static string NamespaceIds(string svg, string prefix)
    {
        var ids = SvgId().Matches(svg).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        return ids.Count == 0
            ? svg
            : SvgIdOrReference()
                .Replace(svg, m =>
                    ids.Contains(m.Groups["id"].Value)
                        ? m.Groups["head"].Value + prefix + m.Groups["id"].Value + m.Groups["tail"].Value
                        : m.Value
                );
    }

    private static string Hash(string language, string source) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(language + "\n" + source)));

    private Uri BaseWithSlash() =>
        options.BaseUrl.AbsoluteUri[^1] == '/' ? options.BaseUrl : new Uri(options.BaseUrl.AbsoluteUri + "/");

    // Reads at most MaxSvgBytes; null when the answer is larger.
    private string? ReadBounded(HttpContent content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var buffer = ArrayPool<byte>.Shared.Rent(options.MaxSvgBytes + 1);
        try
        {
            using var stream = content.ReadAsStream(cancellationToken);
            var read = stream.ReadAtLeast(buffer.AsSpan(0, options.MaxSvgBytes + 1), options.MaxSvgBytes + 1, false);
            return read > options.MaxSvgBytes ? null : Encoding.UTF8.GetString(buffer, 0, read);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The {Language} diagram could not be rendered by Kroki ({Reason}); the source is shown instead."
    )]
    private static partial void LogFailed(ILogger logger, string language, string reason, Exception? exception);

    [GeneratedRegex(@"\sid=""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex SvgId();

    // id="x", href="#x" (also xlink:href) and url(#x)
    [GeneratedRegex(@"(?<head>\sid=""|href=""#|url\(#)(?<id>[^""\)]+)(?<tail>""|\))", RegexOptions.CultureInvariant)]
    private static partial Regex SvgIdOrReference();

    // SVG from the service is inlined into the page. The CSP already blocks scripts; this keeps active content out as well.
    [GeneratedRegex(
        @"<\s*(script|foreignObject|iframe|embed|object)|\son[a-z]+\s*=|javascript:",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Unsafe();
}
