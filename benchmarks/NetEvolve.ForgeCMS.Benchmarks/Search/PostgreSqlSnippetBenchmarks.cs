namespace NetEvolve.ForgeCMS.Benchmarks.Search;

using System.Reflection;
using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Benchmarks.Store;
using NetEvolve.ForgeCMS.PostgreSql.Content;

/// <summary>The snippet of one body in the PostgreSQL index; no database is needed.</summary>
[MemoryDiagnoser]
[Config(typeof(ShortInProcessConfig))]
public class PostgreSqlSnippetBenchmarks
{
    private static readonly string[] _terms = ["NEEDLE"];
    private Func<string, IReadOnlyList<string>, List<SearchSnippetPart>> _snippet = null!;
    private string _body = null!;

    /// <summary>Characters of the body.</summary>
    [Params(1024, 32 * 1024, 256 * 1024)]
    public int BodyChars { get; set; }

    /// <summary>Where the searched word is; <see cref="MatchPosition.TitleOnly"/> means not in the body.</summary>
    [Params(MatchPosition.Early, MatchPosition.Late, MatchPosition.TitleOnly)]
    public MatchPosition Match { get; set; }

    /// <summary>Binds the private method.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _snippet = typeof(PostgreSqlBuilderExtensions)
            .Assembly.GetType("NetEvolve.ForgeCMS.PostgreSql.Search.PostgreSqlSearchIndex", throwOnError: true)!
            .GetMethod("Snippet", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<string, IReadOnlyList<string>, List<SearchSnippetPart>>>();
        _body = SearchContent.Body(BodyChars, Match);
    }

    /// <summary>One snippet.</summary>
    [Benchmark]
    public IReadOnlyList<SearchSnippetPart> Snippet() => _snippet(_body, _terms);
}
