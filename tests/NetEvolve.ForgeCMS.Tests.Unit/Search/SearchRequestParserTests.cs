namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Search;

public class SearchRequestParserTests
{
    private static QueryCollection Query(params (string Key, string[] Values)[] pairs) =>
        new(pairs.ToDictionary(p => p.Key, p => new StringValues(p.Values)));

    [Test]
    public async Task NoQuery_IsTheFormPage()
    {
        var target = SearchRequestParser.Parse(new QueryCollection());

        _ = await Assert.That(target!.IsForm).IsTrue();
        _ = await Assert.That(target.Text).IsEmpty();
    }

    [Test]
    public async Task EmptyQuery_IsTheFormPage_EvenWithAHugePage()
    {
        var target = SearchRequestParser.Parse(Query(("q", [""]), ("page", ["999999"])));

        _ = await Assert.That(target!.IsForm).IsTrue();
    }

    [Test]
    public async Task Query_IsNormalized_AndPageIsTen()
    {
        var target = SearchRequestParser.Parse(Query(("q", ["Hello, World"]), ("page", ["2"])));

        _ = await Assert.That(target!.Error).IsNull();
        _ = await Assert.That(target.Text).IsEqualTo("HELLO WORLD");
        _ = await Assert.That(target.Query!.Page).IsEqualTo(2);
        _ = await Assert.That(target.Query.PageSize).IsEqualTo(10);
    }

    [Test]
    public async Task LoneSurrogate_IsRejectedAsInvalidCharacters_AndNotEchoed()
    {
        var target = SearchRequestParser.Parse(Query(("q", ["abc\uD800def"])));

        _ = await Assert.That(target!.Error).IsEqualTo(SearchQueryError.InvalidCharacters);
        _ = await Assert.That(target.Text).IsEmpty();
        _ = await Assert.That(target.IsForm).IsFalse();
    }

    [Test]
    public async Task InvalidPaging_StillEchoesAValidQuery()
    {
        var target = SearchRequestParser.Parse(Query(("q", ["alpha"]), ("page", ["101"])));

        _ = await Assert.That(target!.Error).IsEqualTo(SearchQueryError.InvalidPaging);
        _ = await Assert.That(target.Text).IsEqualTo("ALPHA");
    }

    [Test]
    [Arguments("0")]
    [Arguments("-5")]
    [Arguments("2147483648")]
    [Arguments("99999999999999999999999999999999999999")]
    public async Task OutOfRangeNumbers_AreInvalidPaging(string page)
    {
        var target = SearchRequestParser.Parse(Query(("q", ["a"]), ("page", [page])));

        _ = await Assert.That(target!.Error).IsEqualTo(SearchQueryError.InvalidPaging);
    }

    [Test]
    [Arguments("")]
    [Arguments("x")]
    [Arguments("1 ")]
    [Arguments("1e3")]
    [Arguments("--1")]
    [Arguments("+")]
    [Arguments("٣")]
    public async Task NotANumber_IsNull(string page)
    {
        _ = await Assert.That(SearchRequestParser.Parse(Query(("q", ["a"]), ("page", [page])))).IsNull();
    }

    [Test]
    public async Task RepeatedParameters_AreNull()
    {
        _ = await Assert.That(SearchRequestParser.Parse(Query(("q", ["a", "b"])))).IsNull();
        _ = await Assert.That(SearchRequestParser.Parse(Query(("q", ["a"]), ("page", ["1", "1"])))).IsNull();
    }

    [Test]
    public async Task OnlyTheFormPage_HasACacheKey()
    {
        var form = new SearchTarget(null, null, string.Empty);
        var result = SearchRequestParser.Parse(Query(("q", ["a"])))!;
        var rejected = SearchRequestParser.Parse(Query(("q", ["%"])))!;

        _ = await Assert.That(PageCacheKeys.KeyOf(form)).IsNotNull();
        _ = await Assert
            .That(PageCacheKeys.KeyOf(form, "Production"))
            .IsNotEqualTo(PageCacheKeys.KeyOf(form, "Development"));
        _ = await Assert.That(PageCacheKeys.KeyOf(result)).IsNull();
        _ = await Assert.That(PageCacheKeys.KeyOf(rejected)).IsNull();
    }
}
