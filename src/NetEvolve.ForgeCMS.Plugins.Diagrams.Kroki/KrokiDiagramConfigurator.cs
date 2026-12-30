namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

using System.Buffers;
using System.Net.Http.Headers;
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
    ILogger<KrokiDiagramConfigurator> logger
) : IMarkdownPipelineConfigurator
{
    public void Configure(MarkdownPipelineBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.DocumentProcessed += Process;
    }

    private void Process(MarkdownDocument document)
    {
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
            if (TryRender(language, source) is not { } svg)
            {
                continue;
            }

            var html = new HtmlBlock(null) { Lines = new StringLineGroup(1) };
            html.Lines.Add(
                new StringSlice($"<div class=\"forge-diagram\" data-diagram=\"{language}\">\n{svg}\n</div>")
            );
            var index = parent.IndexOf(block);
            parent.RemoveAt(index);
            parent.Insert(index, html);
        }
    }

    // ponytail: the Markdig pipeline is synchronous, so this blocks a thread per uncached diagram; one request per content version.
    private string? TryRender(string language, string source)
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
                return null;
            }

            var body = ReadBounded(response.Content, cts.Token);
            if (body is null)
            {
                LogFailed(logger, language, "the answer is larger than MaxSvgBytes", null);
                return null;
            }

            var start = body.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
            var svg = start < 0 ? "" : body[start..].TrimEnd();
            if (!svg.EndsWith("</svg>", StringComparison.OrdinalIgnoreCase) || Unsafe().IsMatch(svg))
            {
                LogFailed(logger, language, "the answer is not a safe SVG", null);
                return null;
            }

            return svg;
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
            return null;
        }
    }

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

    // SVG from the service is inlined into the page. The CSP already blocks scripts; this keeps active content out as well.
    [GeneratedRegex(
        @"<\s*(script|foreignObject|iframe|embed|object)|\son[a-z]+\s*=|javascript:",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Unsafe();
}
