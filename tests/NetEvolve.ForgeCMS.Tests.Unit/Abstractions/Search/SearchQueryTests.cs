namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Search;

public class SearchQueryTests
{
    private static SearchQuery Create(string? text, int page = 1, int pageSize = 10) =>
        SearchQuery.TryCreate(text, page, pageSize, out var query, out var error)
            ? query
            : throw new InvalidOperationException($"Rejected: {error}");

    private static SearchQueryError Reject(string? text, int page = 1, int pageSize = 10) =>
        SearchQuery.TryCreate(text, page, pageSize, out var query, out var error) || query is not null
            ? throw new InvalidOperationException("Accepted")
            : error;

    [Test]
    public async Task Limits_HaveTheDecidedValues()
    {
        int[] actual =
        [
            SearchLimits.MaxQueryLength,
            SearchLimits.MaxTerms,
            SearchLimits.MaxTermLength,
            SearchLimits.MaxPage,
            SearchLimits.MaxPageSize,
            SearchLimits.MaxDocuments,
            SearchLimits.MaxBodyLength,
            SearchLimits.MaxCandidates,
        ];

        _ = await Assert.That(actual).IsEquivalentTo([200, 8, 64, 100, 50, 50_000, 262_144, 10_000]);
    }

    [Test]
    public async Task TryCreate_PlainWords_KeepsOrderAndPaging()
    {
        var query = Create("forge  cms", 3, 25);

        _ = await Assert.That(query.Terms).IsEquivalentTo(["FORGE", "CMS"]);
        _ = await Assert.That(query.Text).IsEqualTo("FORGE CMS");
        _ = await Assert.That(query.Page).IsEqualTo(3);
        _ = await Assert.That(query.PageSize).IsEqualTo(25);
    }

    [Test]
    public async Task Equality_IsByTermsAndPaging()
    {
        var query = Create("a b", 2, 20);

        _ = await Assert.That(query.Equals((object)Create("A B", 2, 20))).IsTrue();
        _ = await Assert.That(query.GetHashCode()).IsEqualTo(Create("a  b", 2, 20).GetHashCode());
        _ = await Assert.That(query.Equals((object)"a b")).IsFalse();
        _ = await Assert.That(query).IsNotEqualTo(Create("a b", 2, 21));
        _ = await Assert.That(query).IsNotEqualTo(Create("b a", 2, 20));
        _ = await Assert.That(Equals(query, null)).IsFalse();
        _ = await Assert.That(Create("a").Equals(query)).IsFalse();
    }

    [Test]
    public async Task ResultModels_CarryTheirValues()
    {
        var part = new SearchSnippetPart("text", true);
        var item = new SearchResultItem(new Uri("/p", UriKind.Relative), "T", [part], null);
        var model = new SearchResultsModel("q", SearchQueryError.Empty, SearchIndexState.Building, [item], 1, 1, 1);
        var hit = new SearchHit(new NetEvolve.ForgeCMS.Abstractions.Content.ContentPath("p"), "T", [part], null);
        var result = new SearchResult([hit], 1, SearchIndexState.Ready);

        _ = await Assert.That(model with { Page = 2 }).IsNotEqualTo(model);
        _ = await Assert.That(model.PreviousPageUrl).IsNull();
        _ = await Assert.That(model.NextPageUrl).IsNull();
        _ = await Assert.That(model.Results[0].Snippet[0]).IsEqualTo(part);
        _ = await Assert.That(item with { Title = "U" }).IsNotEqualTo(item);
        _ = await Assert.That(result.Hits[0].Path.Value).IsEqualTo("p");
        _ = await Assert.That(model.ToString()).Contains("Query");
        _ = await Assert.That(item.ToString()).Contains("Title");
        _ = await Assert.That(item.GetHashCode()).IsEqualTo((item with { }).GetHashCode());
        _ = await Assert.That(model.GetHashCode()).IsEqualTo((model with { }).GetHashCode());
    }

    [Test]
    public async Task TryCreate_SameTermsInOtherCase_AreEqualQueries()
    {
        _ = await Assert.That(Create("fOrGe")).IsEqualTo(Create("FORGE"));
        _ = await Assert.That(Create("forge")).IsNotEqualTo(Create("forge", 2));
    }

    [Test]
    [Arguments("e\u0301", "\u00E9")]
    [Arguments("\uFF21\uFF22", "ab")]
    [Arguments("\U0001D400", "a")]
    [Arguments("\u212B", "\u00E5")]
    public async Task TryCreate_UnicodeForms_GiveTheSameTerms(string left, string right) =>
        await Assert.That(Create(left).Terms).IsEquivalentTo(Create(right).Terms);

    [Test]
    [Arguments("c#,net;a-b", "C NET A B")]
    [Arguments("\"quoted phrase\"", "QUOTED PHRASE")]
    [Arguments("a AND b OR -c", "A AND B OR C")]
    [Arguments("wild*card?", "WILD CARD")]
    [Arguments("a\u200Bb", "A B")]
    [Arguments("a\u00ADb", "A B")]
    [Arguments("a\uE000b", "A B")]
    [Arguments("a\U0001F600b", "A B")]
    [Arguments("(a)[b]{c}", "A B C")]
    public async Task TryCreate_Punctuation_OnlySeparates(string text, string expected) =>
        await Assert.That(Create(text).Text).IsEqualTo(expected);

    [Test]
    [Arguments("a\tb")]
    [Arguments("a\nb")]
    [Arguments("a\r\nb")]
    [Arguments("a\u000Bb")]
    [Arguments("a\u000Cb")]
    [Arguments("a\u00A0b")]
    [Arguments("a\u2003b")]
    [Arguments("a\u3000b")]
    [Arguments("  a   b  ")]
    public async Task TryCreate_EveryWhitespaceForm_Separates(string text) =>
        await Assert.That(Create(text).Terms).IsEquivalentTo(["A", "B"]);

    [Test]
    public async Task TryCreate_DuplicateTerms_AreRemovedKeepingTheFirst()
    {
        var query = Create("b a B a b c");

        _ = await Assert.That(query.Terms).IsEquivalentTo(["B", "A", "C"]);
    }

    [Test]
    public async Task TryCreate_ManyDuplicates_DoNotCountTowardsTheLimit()
    {
        var text = string.Join(' ', Enumerable.Repeat("a b", 40));

        _ = await Assert.That(text.Length).IsLessThanOrEqualTo(SearchLimits.MaxQueryLength);
        _ = await Assert.That(Create(text).Terms.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments("\u041F\u0440\u0438\u0432\u0435\u0442", "\u041F\u0420\u0418\u0412\u0415\u0422")]
    [Arguments("\u641C\u7D22 \u5F15\u6451", "\u641C\u7D22 \u5F15\u6451")]
    [Arguments("\u0645\u0631\u062D\u0628\u0627", "\u0645\u0631\u062D\u0628\u0627")]
    [Arguments("\u0663\u0664", "\u0663\u0664")]
    [Arguments("\u03B1\u03B2\u03B3", "\u0391\u0392\u0393")]
    public async Task TryCreate_NonLatinScripts_AreTerms(string text, string expected) =>
        await Assert.That(Create(text).Text).IsEqualTo(expected);

    [Test]
    [Arguments("\u0939\u093F\u0928\u094D\u0926\u0940")]
    [Arguments("\u0E01\u0E38\u0E48")]
    [Arguments("a\u0300\u0323")]
    public async Task TryCreate_CombiningMarks_StayInsideTheirWord(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        var query = Create(word);

        _ = await Assert.That(query.Terms.Count).IsEqualTo(1);
        _ = await Assert
            .That(query.Terms[0])
            .IsEqualTo(word.Normalize(System.Text.NormalizationForm.FormKC).ToUpperInvariant());
    }

    [Test]
    [Arguments("a\u0000b")]
    [Arguments("\u0007")]
    [Arguments("a\u007Fb")]
    [Arguments("a\u001Bb")]
    [Arguments("a\u009Fb")]
    [Arguments("a\u0378b")]
    [Arguments("a\uFFFFb")]
    [Arguments("a\uD800b")]
    [Arguments("a\uDC00")]
    public async Task TryCreate_ControlUnassignedOrBrokenSurrogate_IsInvalidCharacters(string text) =>
        await Assert.That(Reject(text)).IsEqualTo(SearchQueryError.InvalidCharacters);

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("\t\n")]
    [Arguments("!!! ??? ---")]
    [Arguments("\U0001F600")]
    [Arguments("\u0301 \u0E48")]
    public async Task TryCreate_NoTerm_IsEmpty(string? text) =>
        await Assert.That(Reject(text)).IsEqualTo(SearchQueryError.Empty);

    [Test]
    public async Task TryCreate_QueryLength_EdgeAndBeyond()
    {
        var atLimit = string.Concat(Enumerable.Repeat("a ", 99)) + "aa";

        _ = await Assert.That(atLimit.Length).IsEqualTo(SearchLimits.MaxQueryLength);
        _ = await Assert.That(Create(atLimit).Terms).IsEquivalentTo(["A", "AA"]);
        _ = await Assert.That(Reject(atLimit + "a")).IsEqualTo(SearchQueryError.TooLong);
        _ = await Assert.That(Reject(new string('a', 201))).IsEqualTo(SearchQueryError.TooLong);
        _ = await Assert.That(Reject(new string(' ', 201))).IsEqualTo(SearchQueryError.TooLong);
    }

    [Test]
    public async Task TryCreate_TermCount_EdgeAndBeyond()
    {
        _ = await Assert.That(Create("a b c d e f g h").Terms.Count).IsEqualTo(SearchLimits.MaxTerms);
        _ = await Assert.That(Reject("a b c d e f g h i")).IsEqualTo(SearchQueryError.TooManyTerms);
    }

    [Test]
    public async Task TryCreate_TermLength_EdgeAndBeyond()
    {
        _ = await Assert.That(Create(new string('a', 64)).Terms[0].Length).IsEqualTo(SearchLimits.MaxTermLength);
        _ = await Assert.That(Reject(new string('a', 65))).IsEqualTo(SearchQueryError.TermTooLong);
        _ = await Assert.That(Create(string.Concat(Enumerable.Repeat("\u0E01\u0E38", 32))).Terms.Count).IsEqualTo(1);
        _ = await Assert
            .That(Reject(string.Concat(Enumerable.Repeat("\u0E01\u0E38", 33))))
            .IsEqualTo(SearchQueryError.TermTooLong);
    }

    [Test]
    public async Task TryCreate_TermLength_IsMeasuredAfterNormalization() =>
        // 40 decomposed pairs compose to 40 characters: fine although the raw text has 80.
        await Assert.That(Create(string.Concat(Enumerable.Repeat("e\u0301", 40))).Terms[0].Length).IsEqualTo(40);

    [Test]
    [Arguments(0, 10)]
    [Arguments(-1, 10)]
    [Arguments(101, 10)]
    [Arguments(1, 0)]
    [Arguments(1, -5)]
    [Arguments(1, 51)]
    [Arguments(int.MaxValue, 10)]
    [Arguments(1, int.MaxValue)]
    public async Task TryCreate_PagingOutOfRange_IsInvalidPaging(int page, int pageSize)
    {
        _ = await Assert.That(Reject("a", page, pageSize)).IsEqualTo(SearchQueryError.InvalidPaging);
        _ = await Assert.That(Reject(null, page, pageSize)).IsEqualTo(SearchQueryError.InvalidPaging);
    }

    [Test]
    [Arguments(1, 1)]
    [Arguments(100, 50)]
    public async Task TryCreate_PagingEdges_Pass(int page, int pageSize)
    {
        var query = Create("a", page, pageSize);

        _ = await Assert.That(query.Page).IsEqualTo(page);
        _ = await Assert.That(query.PageSize).IsEqualTo(pageSize);
    }

    [Test]
    public async Task SearchQueryError_EveryValueIsProducedByTryCreate()
    {
        var produced = new HashSet<SearchQueryError>
        {
            Reject(""),
            Reject(new string('a', 201)),
            Reject("a b c d e f g h i"),
            Reject(new string('a', 65)),
            Reject("\u0000"),
            Reject("a", 0, 1),
        };

        _ = await Assert.That(produced).IsEquivalentTo(Enum.GetValues<SearchQueryError>());
    }
}
