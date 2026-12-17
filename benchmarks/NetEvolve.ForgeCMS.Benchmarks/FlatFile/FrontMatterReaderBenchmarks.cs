namespace NetEvolve.ForgeCMS.Benchmarks.FlatFile;

using System.Text;
using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>Benchmarks the front matter split with a synthetic document of about 10 KB.</summary>
[MemoryDiagnoser]
public class FrontMatterReaderBenchmarks
{
    private const int TargetSize = 10 * 1024;

    private string _text = null!;

    /// <summary>Builds the synthetic document: 10 front matter keys (5 typed, a list, a nested mapping) and a Markdown body.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var builder = new StringBuilder(
            """
            ---
            id: 3f2b8c1e-5a4d-4e6f-9b7a-1c2d3e4f5a6b
            title: Synthetic benchmark document
            date: 2026-01-15T10:30:00Z
            order: 7
            draft: false
            slug: synthetic-benchmark-document
            summary: A short synthetic summary used only for measuring.
            tags: [alpha, beta, gamma, delta]
            seo:
              description: Synthetic description
              noindex: false
            ---

            """
        );
        while (builder.Length < TargetSize)
        {
            _ = builder.Append(
                "## Section heading\n\nParagraph with *emphasis*, **strong text** and a [link](https://example.org/page).\n\n- first item\n- second item\n\n"
            );
        }

        _text = builder.ToString();
    }

    /// <summary>Splits the document and parses its front matter.</summary>
    /// <returns>The parsed document.</returns>
    [Benchmark]
    public FrontMatterDocument Read() => FrontMatterReader.Read(_text);
}
