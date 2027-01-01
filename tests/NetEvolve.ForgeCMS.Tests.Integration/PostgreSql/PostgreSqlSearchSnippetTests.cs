namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.PostgreSql.Search;

/// <summary>The snippet of <see cref="PostgreSqlSearchIndex"/>; needs no database.</summary>
public class PostgreSqlSearchSnippetTests
{
    [Test]
    [Arguments("zeta ", "")]
    [Arguments("", " zeta")]
    [Arguments("", "")]
    public async Task Snippet_AllocationDoesNotGrowWithTheBody(string first, string last)
    {
        var small = Allocated(first, last, 100);
        var large = Allocated(first, last, 20_000);

        _ = await Assert.That(large - small).IsLessThan(8_192);
    }

    [Test]
    public async Task Snippet_MarksAsciiAndNormalizedWordsBeforeAndAfterNonAsciiText()
    {
        var parts = PostgreSqlSearchIndex.Snippet("gr\u00fcn Zebra \uFF5A\uFF45\uFF54\uFF41 zetas", ["ZETA"]);

        _ = await Assert
            .That(parts.Where(p => p.IsMatch).Select(p => p.Text))
            .IsEquivalentTo(["\uFF5A\uFF45\uFF54\uFF41", "zetas"]);
        _ = await Assert
            .That(string.Concat(parts.Select(p => p.Text)))
            .IsEqualTo("gr\u00fcn Zebra \uFF5A\uFF45\uFF54\uFF41 zetas");
    }

    private static long Allocated(string first, string last, int words)
    {
        var body = first + string.Concat(Enumerable.Repeat("lorem ipsum ", words)) + last;
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = PostgreSqlSearchIndex.Snippet(body, ["ZETA"]);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
