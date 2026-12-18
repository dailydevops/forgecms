namespace NetEvolve.ForgeCMS.Benchmarks.Markdown;

using System.Text;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

/// <summary>Benchmarks the Markdown renderer with a synthetic document of about 10 KB.</summary>
[MemoryDiagnoser]
public class MarkdownRendererBenchmarks
{
    private const int TargetSize = 10 * 1024;

    private readonly string _auditDirectory = Path.Combine(
        Path.GetTempPath(),
        "forgecms-audit-" + Guid.NewGuid().ToString("N")
    );
    private ServiceProvider _provider = null!;
    private IMarkdownRenderer _renderer = null!;
    private ContentItem _item = null!;
    private string _markdown = null!;

    /// <summary>Builds the service provider, the synthetic document and warms the fragment cache.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _markdown = CreateDocument();
        _provider = new ServiceCollection()
            .AddLogging()
            .AddForgeCms(o => o.Audit.DataDirectory = _auditDirectory)
            .Services.BuildServiceProvider();
        _renderer = _provider.GetRequiredService<IMarkdownRenderer>();
        _item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "posts",
            Path = new ContentPath("posts/benchmark.md"),
            Title = "Benchmark",
            Body = _markdown,
            Version = new ContentVersion("v1"),
        };

        // Fills the cache so CachedRender measures hits only.
        _ = Complete(_renderer.RenderAsync(_item));
    }

    /// <summary>Releases the service provider and removes the temporary audit directory (best effort).</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _provider.Dispose();
        try
        {
            Directory.Delete(_auditDirectory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the directory may not exist.
        }
    }

    /// <summary>Parses and renders the document without the cache.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark(Baseline = true)]
    public string ParseAndRender() => Complete(_renderer.RenderAsync(_markdown));

    /// <summary>Renders a versioned item whose fragment is already cached.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark]
    public string CachedRender() => Complete(_renderer.RenderAsync(_item));

    private static string Complete(ValueTask<string> render)
    {
        var task = render.AsTask();
        Task.WaitAll(task);
        return task.Status == TaskStatus.RanToCompletion ? ((Task<string>)task).Result : string.Empty;
    }

    private static string CreateDocument()
    {
        const string Section = """
            ## Section heading

            Paragraph with *emphasis*, **strong text**, `inline code` and a [link](https://example.org/page).
            Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt.

            - first item
            - second item with a [relative link](../other)
            - third item

            > A block quote with some synthetic text.

            ```csharp
            public int Add(int a, int b) => a + b;
            ```

            | Name | Value |
            |------|-------|
            | a    | 1     |
            | b    | 2     |

            """;

        var builder = new StringBuilder("# Synthetic document\n\n");
        while (builder.Length < TargetSize)
        {
            _ = builder.Append(Section);
        }

        return builder.ToString();
    }
}
