namespace NetEvolve.ForgeCMS.Tests.Contracts.Search;

using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>
/// Contract every <see cref="ISearchIndex"/> implementation must pass. To run it against an implementation, derive a
/// concrete test class marked with <c>[InheritsTests]</c> and override <see cref="Create"/>; TUnit runs the inherited
/// tests. Each test gets a fresh index that has never been filled.
/// </summary>
public abstract class SearchIndexContractTests
{
    private static readonly DateTimeOffset Day = new(2030, 6, 15, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Creates a fresh index that has never received a document or a <c>ReplaceAllAsync</c> call.</summary>
    /// <returns>The index under test.</returns>
    protected abstract ISearchIndex Create();

    private static SearchDocument Doc(
        string path,
        string title = "Untitled",
        string body = "",
        string[]? tags = null,
        DateTimeOffset? date = null
    ) =>
        new()
        {
            Path = new ContentPath(path),
            Title = title,
            Body = body,
            Tags = tags ?? [],
            Date = date,
        };

    private static async Task<ISearchIndex> ReadyAsync(ISearchIndex index, params SearchDocument[] documents)
    {
        await index.ReplaceAllAsync(documents, default);
        return index;
    }

    private static async Task<SearchResult> Ask(
        ISearchIndex index,
        string text,
        int page = 1,
        int pageSize = SearchLimits.MaxPageSize
    )
    {
        if (!SearchQuery.TryCreate(text, page, pageSize, out var query, out var error))
        {
            throw new InvalidOperationException($"The test query '{text}' was rejected: {error}.");
        }

        return await index.SearchAsync(query, default);
    }

    private static async Task<string[]> Paths(ISearchIndex index, string text) =>
        [.. (await Ask(index, text)).Hits.Select(h => h.Path.Value)];

    // ---- state and empty index -------------------------------------------------------------------------------

    [Test]
    public async Task Search_FreshIndex_IsBuildingAndEmpty()
    {
        var result = await Ask(Create(), "anything");

        _ = await Assert.That(result.Hits).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
        _ = await Assert.That(result.State).IsEqualTo(SearchIndexState.Building);
    }

    [Test]
    public async Task ReplaceAll_WithoutDocuments_SetsReady()
    {
        var index = await ReadyAsync(Create());

        var result = await Ask(index, "anything");

        _ = await Assert.That(result.State).IsEqualTo(SearchIndexState.Ready);
        _ = await Assert.That(result.Hits).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Upsert_BeforeReplaceAll_StaysBuilding_ButIsFound()
    {
        var index = Create();
        await index.UpsertAsync(Doc("a", "Alpha"), default);

        var result = await Ask(index, "alpha");

        _ = await Assert.That(result.State).IsEqualTo(SearchIndexState.Building);
        _ = await Assert.That(result.Hits.Select(h => h.Path.Value)).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task ReplaceAll_Twice_StaysReady()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"));
        await index.ReplaceAllAsync([Doc("b", "Beta")], default);

        _ = await Assert.That((await Ask(index, "beta")).State).IsEqualTo(SearchIndexState.Ready);
    }

    // ---- matching --------------------------------------------------------------------------------------------

    [Test]
    public async Task Search_AllTermsMustMatch()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("both", "Alpha", "beta"),
            Doc("onlyAlpha", "Alpha"),
            Doc("onlyBeta", "Other", "beta")
        );

        _ = await Assert.That(await Paths(index, "alpha beta")).IsEquivalentTo(["both"]);
        _ = await Assert.That((await Ask(index, "alpha beta")).TotalCount).IsEqualTo(1);
        _ = await Assert.That(await Paths(index, "alpha beta gamma")).IsEmpty();
    }

    [Test]
    public async Task Search_TermsMayMatchInDifferentFields()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha", "text", ["beta"]), Doc("b", "x", "alpha beta"));

        _ = await Assert.That(await Paths(index, "alpha beta")).IsEquivalentTo(["a", "b"]);
    }

    [Test]
    public async Task Search_TermMatchesAsWordPrefix_NotInsideOrAfter()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Forgery", "the forge is hot"));

        _ = await Assert.That(await Paths(index, "forg")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "forge")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "orge")).IsEmpty();
        _ = await Assert.That(await Paths(index, "forgecms")).IsEmpty();
        _ = await Assert.That(await Paths(index, "hot")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "ho")).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task Search_EachField_IsSearched()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("title", "Zebra"),
            Doc("tag", "x", "", ["Zebra"]),
            Doc("body", "x", "a zebra here"),
            Doc("none", "x", "nothing", ["other"])
        );

        _ = await Assert.That(await Paths(index, "zebra")).IsEquivalentTo(["title", "tag", "body"]);
    }

    [Test]
    public async Task Search_TagsAreSearchedWordByWord()
    {
        var index = await ReadyAsync(Create(), Doc("a", "x", "", ["Machine Learning", "C#"]));

        _ = await Assert.That(await Paths(index, "learn")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "machine learning")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "c")).IsEquivalentTo(["a"]);
    }

    [Test]
    [Arguments("ALPHA")]
    [Arguments("alpha")]
    [Arguments("aLpHa")]
    public async Task Search_IsCaseInsensitive(string text)
    {
        var index = await ReadyAsync(Create(), Doc("a", "AlPhA"), Doc("b", "x", "alpha"));

        _ = await Assert.That(await Paths(index, text)).IsEquivalentTo(["a", "b"]);
    }

    [Test]
    public async Task Search_UnicodeForms_MatchEachOther()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("composed", "caf\u00E9"),
            Doc("decomposed", "cafe\u0301"),
            Doc("wide", "\uFF57\uFF49\uFF44\uFF45")
        );

        _ = await Assert.That(await Paths(index, "caf\u00E9")).IsEquivalentTo(["composed", "decomposed"]);
        _ = await Assert.That(await Paths(index, "cafe\u0301")).IsEquivalentTo(["composed", "decomposed"]);
        _ = await Assert.That(await Paths(index, "wide")).IsEquivalentTo(["wide"]);
        _ = await Assert.That(await Paths(index, "\uFF57\uFF49")).IsEquivalentTo(["wide"]);
    }

    [Test]
    public async Task Search_PunctuationOnlySeparates()
    {
        var index = await ReadyAsync(Create(), Doc("a", "e-mail", "foo_bar; baz.qux", ["c#"]), Doc("b", "mail", "x"));

        _ = await Assert.That(await Paths(index, "mail")).IsEquivalentTo(["a", "b"]);
        _ = await Assert.That(await Paths(index, "\"e-mail\"")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "bar")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "baz qux")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "c")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "ar")).IsEmpty();
    }

    [Test]
    public async Task Search_NonLatinScriptsAndCombiningMarks()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("hindi", "\u0939\u093F\u0928\u094D\u0926\u0940"),
            Doc("cyrillic", "x", "\u041F\u0440\u0438\u0432\u0435\u0442 \u043C\u0438\u0440"),
            Doc("cjk", "\u641C\u7D22\u5F15\u6451")
        );

        _ = await Assert.That(await Paths(index, "\u0939\u093F\u0928\u094D\u0926\u0940")).IsEquivalentTo(["hindi"]);
        _ = await Assert.That(await Paths(index, "\u0939\u093F\u0928")).IsEquivalentTo(["hindi"]);
        _ = await Assert.That(await Paths(index, "\u043F\u0440\u0438\u0432")).IsEquivalentTo(["cyrillic"]);
        _ = await Assert.That(await Paths(index, "\u641C\u7D22")).IsEquivalentTo(["cjk"]);
    }

    [Test]
    public async Task Search_HitCarriesTheIndexedValues_AsPlainText()
    {
        var index = await ReadyAsync(Create(), Doc("p/a", "<b>Bold</b> & \"quoted\"", date: Day));

        var hit = (await Ask(index, "bold")).Hits.Single();

        _ = await Assert.That(hit.Path).IsEqualTo(new ContentPath("p/a"));
        _ = await Assert.That(hit.Title).IsEqualTo("<b>Bold</b> & \"quoted\"");
        _ = await Assert.That(hit.Date).IsEqualTo(Day);
    }

    // ---- ranking ---------------------------------------------------------------------------------------------

    [Test]
    public async Task Ranking_TitleOutweighsTagOutweighsBody()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("body", "x", "zeta"), // 1
            Doc("title", "zeta"), // 4
            Doc("tag", "x", "", ["zeta"]), // 2
            Doc("a-tag-body", "x", "zeta", ["zeta"]) // 3: still below a title match
        );

        _ = await Assert
            .That((await Paths(index, "zeta")).SequenceEqual(["title", "a-tag-body", "tag", "body"]))
            .IsTrue();
    }

    [Test]
    public async Task Ranking_WeightsAddUpPerTermAndField()
    {
        // alpha beta: title 4, tag 2, body 1 per term. Paths run against the expected order, so a tie shows up.
        var index = await ReadyAsync(
            Create(),
            Doc("a-body-body", "x", "alpha beta"), // 1 + 1 = 2
            Doc("b-tag-body", "x", "beta", ["alpha"]), // 2 + 1 = 3
            Doc("c-tag-tag", "x", "", ["alpha", "beta"]), // 2 + 2 = 4
            Doc("d-title-body", "alpha", "beta"), // 4 + 1 = 5
            Doc("e-title-title", "alpha beta") // 4 + 4 = 8
        );

        _ = await Assert
            .That(
                (await Paths(index, "alpha beta")).SequenceEqual([
                    "e-title-title",
                    "d-title-body",
                    "c-tag-tag",
                    "b-tag-body",
                    "a-body-body",
                ])
            )
            .IsTrue();
    }

    [Test]
    public async Task Ranking_AFieldCountsOnceNoMatterHowOftenTheTermOccurs()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("a-many", "x", string.Join(' ', Enumerable.Repeat("zeta", 50)), date: Day),
            Doc("b-one", "x", "zeta", date: Day.AddDays(1)),
            Doc("c-title", "zeta")
        );

        // c-title (4) first; the two body-only documents tie at 1 and fall back to the newer date.
        _ = await Assert.That((await Paths(index, "zeta")).SequenceEqual(["c-title", "b-one", "a-many"])).IsTrue();
    }

    [Test]
    public async Task Ranking_AllFieldsOfOneTermAdd()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("all", "zeta", "zeta", ["zeta"]), // 7
            Doc("title-tag", "zeta", "", ["zeta"]), // 6
            Doc("title", "zeta") // 4
        );

        _ = await Assert.That((await Paths(index, "zeta")).SequenceEqual(["all", "title-tag", "title"])).IsTrue();
    }

    [Test]
    public async Task Ranking_TiesAreOrderedByDateThenPath()
    {
        var older = Day.AddYears(-1);
        var index = await ReadyAsync(
            Create(),
            Doc("p/z-none", "zeta"),
            Doc("p/c-new", "zeta", date: Day),
            Doc("p/y-none", "zeta"),
            Doc("p/a-old", "zeta", date: older),
            Doc("p/b-new", "zeta", date: Day)
        );

        _ = await Assert
            .That((await Paths(index, "zeta")).SequenceEqual(["p/b-new", "p/c-new", "p/a-old", "p/y-none", "p/z-none"]))
            .IsTrue();
    }

    [Test]
    public async Task Ranking_PathTieBreakIsOrdinal_NotCultureSensitive()
    {
        var index = await ReadyAsync(Create(), Doc("a", "zeta"), Doc("B", "zeta"), Doc("_", "zeta"), Doc("Z", "zeta"));

        // Ordinal: '_' (0x5F) is after the capital letters and before the small ones.
        _ = await Assert.That((await Paths(index, "zeta")).SequenceEqual(["B", "Z", "_", "a"])).IsTrue();
    }

    [Test]
    public async Task Ranking_DatesAreComparedAsInstants()
    {
        var instantA = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var sameInstantOtherOffset = new DateTimeOffset(2030, 1, 1, 14, 0, 0, TimeSpan.FromHours(2));
        var later = new DateTimeOffset(2030, 1, 1, 12, 30, 0, TimeSpan.Zero);
        var index = await ReadyAsync(
            Create(),
            Doc("b", "zeta", date: instantA),
            Doc("a", "zeta", date: sameInstantOtherOffset),
            Doc("c", "zeta", date: later)
        );

        _ = await Assert.That((await Paths(index, "zeta")).SequenceEqual(["c", "a", "b"])).IsTrue();
    }

    [Test]
    public async Task Ranking_ScoreBeatsDate()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("old-title", "zeta", date: Day.AddYears(-5)),
            Doc("new-body", "x", "zeta", date: Day)
        );

        _ = await Assert.That((await Paths(index, "zeta")).SequenceEqual(["old-title", "new-body"])).IsTrue();
    }

    // ---- paging ----------------------------------------------------------------------------------------------

    [Test]
    public async Task Paging_SlicesTheOrderedList_AndReportsTheTotal()
    {
        var documents = Enumerable.Range(0, 7).Select(i => Doc($"d/{i}", "zeta", date: Day.AddDays(-i))).ToArray();
        var index = await ReadyAsync(Create(), documents);

        var one = await Ask(index, "zeta", 1, 3);
        var two = await Ask(index, "zeta", 2, 3);
        var three = await Ask(index, "zeta", 3, 3);
        var four = await Ask(index, "zeta", 4, 3);

        _ = await Assert.That(one.Hits.Select(h => h.Path.Value)).IsEquivalentTo(["d/0", "d/1", "d/2"]);
        _ = await Assert.That(two.Hits.Select(h => h.Path.Value)).IsEquivalentTo(["d/3", "d/4", "d/5"]);
        _ = await Assert.That(three.Hits.Select(h => h.Path.Value)).IsEquivalentTo(["d/6"]);
        _ = await Assert.That(four.Hits).IsEmpty();
        _ = await Assert
            .That(new[] { one.TotalCount, two.TotalCount, three.TotalCount, four.TotalCount })
            .IsEquivalentTo([7, 7, 7, 7]);
    }

    [Test]
    public async Task Paging_TheLargestPageSizeAndPage_AreServed()
    {
        var documents = Enumerable.Range(0, 60).Select(i => Doc($"d/{i:D3}", "zeta")).ToArray();
        var index = await ReadyAsync(Create(), documents);

        var first = await Ask(index, "zeta", 1, SearchLimits.MaxPageSize);
        var deep = await Ask(index, "zeta", SearchLimits.MaxPage, SearchLimits.MaxPageSize);

        _ = await Assert.That(first.Hits.Count).IsEqualTo(50);
        _ = await Assert.That(first.TotalCount).IsEqualTo(60);
        _ = await Assert.That(deep.Hits).IsEmpty();
        _ = await Assert.That(deep.TotalCount).IsEqualTo(60);
    }

    // ---- write operations ------------------------------------------------------------------------------------

    [Test]
    public async Task Upsert_NewPath_AddsTheDocument()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"));
        await index.UpsertAsync(Doc("b", "Beta"), default);

        _ = await Assert.That(await Paths(index, "beta")).IsEquivalentTo(["b"]);
        _ = await Assert.That(await Paths(index, "alpha")).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task Upsert_ExistingPath_ReplacesAllFieldsAndTheDate()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha", "gamma", ["delta"], Day));
        await index.UpsertAsync(Doc("a", "Beta", "epsilon", ["zeta"], Day.AddDays(1)), default);

        _ = await Assert.That(await Paths(index, "alpha")).IsEmpty();
        _ = await Assert.That(await Paths(index, "gamma")).IsEmpty();
        _ = await Assert.That(await Paths(index, "delta")).IsEmpty();
        _ = await Assert.That(await Paths(index, "beta epsilon zeta")).IsEquivalentTo(["a"]);
        var result = await Ask(index, "beta");
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
        _ = await Assert.That(result.Hits.Single().Date).IsEqualTo(Day.AddDays(1));
    }

    [Test]
    public async Task Upsert_PathsAreCaseSensitive()
    {
        var index = await ReadyAsync(Create(), Doc("About", "Alpha"));
        await index.UpsertAsync(Doc("about", "Beta"), default);

        _ = await Assert.That((await Ask(index, "alpha beta")).TotalCount).IsEqualTo(0);
        _ = await Assert.That(await Paths(index, "alpha")).IsEquivalentTo(["About"]);
        _ = await Assert.That(await Paths(index, "beta")).IsEquivalentTo(["about"]);
    }

    [Test]
    public async Task Remove_RemovesTheDocument_AndIgnoresUnknownPaths()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"), Doc("b", "Alpha"));

        await index.RemoveAsync(new ContentPath("a"), default);
        await index.RemoveAsync(new ContentPath("a"), default);
        await index.RemoveAsync(new ContentPath("never"), default);
        await index.RemoveAsync(new ContentPath("B"), default);

        var result = await Ask(index, "alpha");
        _ = await Assert.That(result.Hits.Select(h => h.Path.Value)).IsEquivalentTo(["b"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Remove_ThenUpsert_BringsTheDocumentBack()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"));
        await index.RemoveAsync(new ContentPath("a"), default);
        await index.UpsertAsync(Doc("a", "Alpha again"), default);

        _ = await Assert.That(await Paths(index, "again")).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task ReplaceAll_ReplacesEverything()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"), Doc("b", "Beta"));
        await index.UpsertAsync(Doc("c", "Gamma"), default);

        await index.ReplaceAllAsync([Doc("b", "Delta"), Doc("d", "Beta")], default);

        _ = await Assert.That(await Paths(index, "alpha")).IsEmpty();
        _ = await Assert.That(await Paths(index, "gamma")).IsEmpty();
        _ = await Assert.That(await Paths(index, "beta")).IsEquivalentTo(["d"]);
        _ = await Assert.That(await Paths(index, "delta")).IsEquivalentTo(["b"]);
    }

    [Test]
    public async Task ReplaceAll_LaterDocumentWithTheSamePath_Wins()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"), Doc("a", "Beta"));

        _ = await Assert.That(await Paths(index, "alpha")).IsEmpty();
        _ = await Assert.That(await Paths(index, "beta")).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task ReplaceAll_DoesNotKeepTheListItReceived()
    {
        var list = new List<SearchDocument> { Doc("a", "Alpha") };
        var index = Create();
        await index.ReplaceAllAsync(list, default);

        list.Clear();

        _ = await Assert.That(await Paths(index, "alpha")).IsEquivalentTo(["a"]);
    }

    // ---- limits ----------------------------------------------------------------------------------------------

    [Test]
    public async Task Limit_Documents_ReplaceAllKeepsTheFirstMaxDocuments()
    {
        var documents = Enumerable
            .Range(0, SearchLimits.MaxDocuments + 1)
            .Select(i => Doc($"d/{i}", $"unique{i}"))
            .ToArray();
        var index = await ReadyAsync(Create(), documents);

        _ = await Assert
            .That(await Paths(index, $"unique{SearchLimits.MaxDocuments - 1}"))
            .IsEquivalentTo([$"d/{SearchLimits.MaxDocuments - 1}"]);
        _ = await Assert.That(await Paths(index, $"unique{SearchLimits.MaxDocuments}")).IsEmpty();
    }

    [Test]
    public async Task Limit_Documents_UpsertOfANewPathIsIgnoredWhenFull_ButExistingPathsAndFreedRoomWork()
    {
        var documents = Enumerable
            .Range(0, SearchLimits.MaxDocuments)
            .Select(i => Doc($"d/{i}", $"unique{i}"))
            .ToArray();
        var index = await ReadyAsync(Create(), documents);

        await index.UpsertAsync(Doc("extra", "overflow"), default);
        await index.UpsertAsync(Doc("d/0", "replaced"), default);

        _ = await Assert.That(await Paths(index, "overflow")).IsEmpty();
        _ = await Assert.That(await Paths(index, "replaced")).IsEquivalentTo(["d/0"]);

        await index.RemoveAsync(new ContentPath("d/1"), default);
        await index.UpsertAsync(Doc("extra", "overflow"), default);

        _ = await Assert.That(await Paths(index, "overflow")).IsEquivalentTo(["extra"]);
    }

    [Test]
    public async Task Limit_Candidates_OnlyTheFirstMaxCandidatesInPathOrderAreScored()
    {
        var documents = Enumerable
            .Range(0, SearchLimits.MaxCandidates)
            .Select(i => Doc($"d/{i:D5}", "x", "common"))
            .Append(Doc("d/99999", "common"))
            .ToArray();
        var index = await ReadyAsync(Create(), documents);

        var result = await Ask(index, "common");

        // d/99999 would rank first (title match) but is the 10,001st match in path order.
        _ = await Assert.That(result.TotalCount).IsEqualTo(SearchLimits.MaxCandidates);
        _ = await Assert.That(result.Hits.Select(h => h.Path.Value)).DoesNotContain("d/99999");
        _ = await Assert
            .That(await Paths(index, "common x"))
            .IsEquivalentTo(Enumerable.Range(0, SearchLimits.MaxPageSize).Select(i => $"d/{i:D5}"));
    }

    [Test]
    public async Task Limit_Body_IsCutAtMaxBodyLength()
    {
        var filler = new string(' ', SearchLimits.MaxBodyLength - 3);
        var index = await ReadyAsync(
            Create(),
            Doc("cut", "x", filler + "needle tail"),
            Doc("inside", "x", "early " + filler[..^10] + " late"),
            Doc("beyond", "x", filler + "   afterwards")
        );

        _ = await Assert.That(await Paths(index, "nee")).IsEquivalentTo(["cut"]);
        _ = await Assert.That(await Paths(index, "needle")).IsEmpty();
        _ = await Assert.That(await Paths(index, "tail")).IsEmpty();
        _ = await Assert.That(await Paths(index, "early")).IsEquivalentTo(["inside"]);
        _ = await Assert.That(await Paths(index, "afterwards")).IsEmpty();
    }

    [Test]
    public async Task Limit_Body_TheTitleAndTagsAreNotAffected()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("a", "headline", new string('a', SearchLimits.MaxBodyLength + 100) + " tail", ["tagged"])
        );

        _ = await Assert.That(await Paths(index, "headline tagged")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "tail")).IsEmpty();
    }

    [Test]
    public async Task Limit_Tags_OnlyTheFirstMaxTagsAreIndexed()
    {
        var tags = Enumerable.Range(0, SearchLimits.MaxTags + 5).Select(i => $"tag{i}x").ToArray();
        var index = await ReadyAsync(Create(), Doc("a", "x", "", tags));

        _ = await Assert.That(await Paths(index, $"tag{SearchLimits.MaxTags - 1}x")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, $"tag{SearchLimits.MaxTags}x")).IsEmpty();
        _ = await Assert.That(await Paths(index, $"tag{SearchLimits.MaxTags + 4}x")).IsEmpty();
    }

    [Test]
    public async Task Limit_Title_IsCutAtMaxTitleLength()
    {
        var atLimit = new string(' ', SearchLimits.MaxTitleLength - 6) + "needle";
        var over = new string(' ', SearchLimits.MaxTitleLength - 6) + "needleXtail";
        var index = await ReadyAsync(Create(), Doc("exact", atLimit, "body"), Doc("over", over + " beyond", "body"));

        _ = await Assert.That(await Paths(index, "needle")).IsEquivalentTo(["exact", "over"]);
        _ = await Assert.That(await Paths(index, "needleXtail")).IsEmpty();
        _ = await Assert.That(await Paths(index, "beyond")).IsEmpty();
    }

    [Test]
    public async Task Limit_Title_OneOverTheLimitIsCut()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("a", new string(' ', SearchLimits.MaxTitleLength - 2) + "xy", ""),
            Doc("b", new string(' ', SearchLimits.MaxTitleLength - 1) + "xy", "")
        );

        _ = await Assert.That(await Paths(index, "xy")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "x")).IsEquivalentTo(["a", "b"]);
    }

    [Test]
    public async Task Limit_Title_ASurrogatePairAtTheBoundaryIsNeverSplit()
    {
        const string pair = "\U00010400";
        var index = await ReadyAsync(
            Create(),
            Doc("whole", new string(' ', SearchLimits.MaxTitleLength - 2) + pair, ""),
            Doc("split", new string(' ', SearchLimits.MaxTitleLength - 1) + pair, "")
        );

        _ = await Assert.That(await Paths(index, pair)).IsEquivalentTo(["whole"]);
    }

    [Test]
    public async Task Limit_Tag_IsCutAtMaxTagLength()
    {
        var pad = new string(' ', SearchLimits.MaxTagLength - 6);
        var index = await ReadyAsync(
            Create(),
            Doc("exact", "x", "", [pad + "needle"]),
            Doc("over", "x", "", [pad + "needleXtail"])
        );

        _ = await Assert.That(await Paths(index, "needle")).IsEquivalentTo(["exact", "over"]);
        _ = await Assert.That(await Paths(index, "needleX")).IsEmpty();
        _ = await Assert.That(await Paths(index, "tail")).IsEmpty();
    }

    [Test]
    public async Task Limit_Tag_AnOverLongTagDoesNotAffectTheValidOnes()
    {
        var tags = new[] { "first", new string('z', SearchLimits.MaxTagLength) + " hidden", "third" };
        var index = await ReadyAsync(Create(), Doc("a", "x", "", tags));

        _ = await Assert.That(await Paths(index, "first third")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "hidden")).IsEmpty();
    }

    [Test]
    public async Task Limit_Tag_ASurrogatePairAtTheBoundaryIsNeverSplit()
    {
        const string pair = "\U00010400";
        var whole = new string(' ', SearchLimits.MaxTagLength - 2) + pair;
        var split = new string(' ', SearchLimits.MaxTagLength - 1) + pair;
        var index = await ReadyAsync(Create(), Doc("whole", "x", "", [whole]), Doc("split", "x", "", [split]));

        _ = await Assert.That(await Paths(index, pair)).IsEquivalentTo(["whole"]);
    }

    // ---- snippets --------------------------------------------------------------------------------------------

    private static string Joined(SearchHit hit) => string.Concat(hit.Snippet.Select(p => p.Text));

    [Test]
    public async Task Snippet_MarksTheWholeMatchingWords_AndKeepsTheOriginalText()
    {
        var index = await ReadyAsync(Create(), Doc("a", "x", "Alpha beta gamma, Alphabet soup."));

        var hit = (await Ask(index, "alph")).Hits.Single();

        _ = await Assert.That(Joined(hit)).IsEqualTo("Alpha beta gamma, Alphabet soup.");
        _ = await Assert
            .That(hit.Snippet.Where(p => p.IsMatch).Select(p => p.Text))
            .IsEquivalentTo(["Alpha", "Alphabet"]);
        _ = await Assert.That(hit.Snippet.All(p => p.Text.Length > 0)).IsTrue();
    }

    [Test]
    public async Task Snippet_OnlyTitleOrTagMatch_IsEmpty()
    {
        var index = await ReadyAsync(
            Create(),
            Doc("title", "zeta", "nothing here"),
            Doc("tag", "x", "nothing here", ["zeta"])
        );

        var result = await Ask(index, "zeta");

        _ = await Assert.That(result.Hits.Count).IsEqualTo(2);
        _ = await Assert.That(result.Hits.All(h => h.Snippet.Count == 0)).IsTrue();
    }

    [Test]
    public async Task Snippet_IsBoundedAndContainsTheFirstMatch_NoMatterWhereItIs()
    {
        var filler = string.Concat(Enumerable.Repeat("lorem ipsum ", 200));
        var index = await ReadyAsync(
            Create(),
            Doc("start", "x", "zeta " + filler),
            Doc("middle", "x", filler + "zeta " + filler),
            Doc("end", "x", filler + "zeta")
        );

        var result = await Ask(index, "zeta");

        _ = await Assert.That(result.Hits.Count).IsEqualTo(3);
        foreach (var hit in result.Hits)
        {
            _ = await Assert.That(Joined(hit).Length).IsLessThanOrEqualTo(SearchLimits.MaxSnippetLength);
            _ = await Assert.That(hit.Snippet.Any(p => p.IsMatch && p.Text == "zeta")).IsTrue();
        }
    }

    [Test]
    [Arguments(230, "zeta")]
    [Arguments(234, "")]
    public async Task Snippet_AWordAtTheEndOfTheWindowIsClippedOrLeftOut(int gap, string tail)
    {
        ArgumentNullException.ThrowIfNull(tail);
        var filler = " " + new string('a', gap) + " ";
        var index = await ReadyAsync(Create(), Doc("a", "x", "zeta" + filler + "zetaxyz more"));

        var hit = (await Ask(index, "zeta")).Hits.Single();

        _ = await Assert.That(Joined(hit)).IsEqualTo("zeta" + filler + tail);
        _ = await Assert.That(hit.Snippet.Count(p => p.IsMatch)).IsEqualTo(tail.Length == 0 ? 1 : 2);
    }

    [Test]
    public async Task Snippet_StartsAtTheEarliestMatchOfAnyTermInTheBody()
    {
        var filler = string.Concat(Enumerable.Repeat("lorem ipsum ", 200));
        var index = await ReadyAsync(Create(), Doc("a", "alpha", "first beta " + filler + "alpha", tags: ["alpha"]));

        var hit = (await Ask(index, "alpha beta")).Hits.Single();

        _ = await Assert.That(Joined(hit).StartsWith("first beta lorem", StringComparison.Ordinal)).IsTrue();
        _ = await Assert.That(hit.Snippet.Where(p => p.IsMatch).Select(p => p.Text)).IsEquivalentTo(["beta"]);
    }

    [Test]
    public async Task Snippet_MarksWordsThatMatchOnlyAfterNormalization()
    {
        const string body = "x \uFF5A\uFF45\uFF54\uFF41 y \uFB01sh z cafe\u0301s";
        var index = await ReadyAsync(Create(), Doc("a", "x", body));

        var hit = (await Ask(index, "zeta fi caf\u00e9")).Hits.Single();

        _ = await Assert.That(Joined(hit)).IsEqualTo(body);
        _ = await Assert
            .That(hit.Snippet.Where(p => p.IsMatch).Select(p => p.Text))
            .IsEquivalentTo(["\uFF5A\uFF45\uFF54\uFF41", "\uFB01sh", "cafe\u0301s"]);
    }

    [Test]
    public async Task Snippet_IsAnExcerptOfTheBody()
    {
        var body =
            string.Concat(Enumerable.Repeat("one two three ", 100))
            + "zeta "
            + string.Concat(Enumerable.Repeat("four five ", 100));
        var index = await ReadyAsync(Create(), Doc("a", "x", body));

        var hit = (await Ask(index, "zeta")).Hits.Single();

        _ = await Assert.That(body.Contains(Joined(hit), StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Snippet_AMatchLongerThanTheLimitIsCut()
    {
        var index = await ReadyAsync(Create(), Doc("a", "x", "zeta" + new string('a', 1000)));

        var hit = (await Ask(index, "zeta")).Hits.Single();

        _ = await Assert.That(Joined(hit).Length).IsLessThanOrEqualTo(SearchLimits.MaxSnippetLength);
        _ = await Assert.That(hit.Snippet.Any(p => p.IsMatch)).IsTrue();
    }

    [Test]
    public async Task Snippet_NeverSplitsASurrogatePair()
    {
        var emoji = string.Concat(Enumerable.Repeat("\U0001F600", 300));
        var index = await ReadyAsync(Create(), Doc("a", "x", emoji + " zeta " + emoji));

        var hit = (await Ask(index, "zeta")).Hits.Single();

        foreach (var part in hit.Snippet)
        {
            _ = await Assert.That(IsWellFormed(part.Text)).IsTrue();
        }

        _ = await Assert.That(Joined(hit).Length).IsLessThanOrEqualTo(SearchLimits.MaxSnippetLength);
    }

    private static bool IsWellFormed(string text)
    {
        try
        {
            _ = new UTF8Encoding(false, true).GetBytes(text);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    [Test]
    public async Task Snippet_HostileTextStaysText()
    {
        const string body = "<script>alert(1)</script> &amp; <img src=x onerror=y> zeta \" ' \u0000 ]]> <!--";
        var index = await ReadyAsync(Create(), Doc("a", "<script>zeta</script>", body));

        var hit = (await Ask(index, "zeta")).Hits.Single();

        _ = await Assert.That(Joined(hit)).IsEqualTo(body);
        _ = await Assert.That(hit.Title).IsEqualTo("<script>zeta</script>");
        _ = await Assert.That(hit.Snippet.Where(p => p.IsMatch).Select(p => p.Text)).IsEquivalentTo(["zeta"]);
    }

    [Test]
    public async Task Snippet_FlagsOnlyWordsThatMatchATerm()
    {
        var index = await ReadyAsync(Create(), Doc("a", "x", "alpha beta gamma delta"));

        var hit = (await Ask(index, "beta delta")).Hits.Single();

        _ = await Assert.That(hit.Snippet.Where(p => p.IsMatch).Select(p => p.Text)).IsEquivalentTo(["beta", "delta"]);
        _ = await Assert
            .That(hit.Snippet.Where(p => !p.IsMatch).Select(p => p.Text))
            .IsEquivalentTo(["alpha ", " gamma "]);
    }

    // ---- cancellation and concurrency ------------------------------------------------------------------------

    [Test]
    public async Task Cancellation_AnAlreadyCancelledToken_Throws()
    {
        var index = await ReadyAsync(Create(), Doc("a", "Alpha"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _ = SearchQuery.TryCreate("alpha", 1, 10, out var query, out _);

        _ = await Assert
            .That(async () => await index.SearchAsync(query!, cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await index.UpsertAsync(Doc("b", "Beta"), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await index.RemoveAsync(new ContentPath("a"), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await index.ReplaceAllAsync([Doc("c", "Gamma")], cts.Token))
            .Throws<OperationCanceledException>();

        // A cancelled call changes nothing.
        _ = await Assert.That(await Paths(index, "alpha")).IsEquivalentTo(["a"]);
        _ = await Assert.That(await Paths(index, "beta")).IsEmpty();
        _ = await Assert.That(await Paths(index, "gamma")).IsEmpty();
    }

    [Test]
    public async Task Concurrency_ParallelWritesAndReads_LoseNothing()
    {
        var index = await ReadyAsync(Create());

        await Parallel.ForEachAsync(Enumerable.Range(0, 200), async (i, ct) =>
        {
            await index.UpsertAsync(Doc($"d/{i}", "zeta"), ct);
            _ = await Ask(index, "zeta");
        });

        _ = await Assert.That((await Ask(index, "zeta", 1, 1)).TotalCount).IsEqualTo(200);
    }

    [Test]
    public async Task Search_NullArguments_Throw()
    {
        var index = Create();

        _ = await Assert.That(async () => await index.SearchAsync(null!, default)).Throws<ArgumentNullException>();
        _ = await Assert.That(async () => await index.UpsertAsync(null!, default)).Throws<ArgumentNullException>();
        _ = await Assert.That(async () => await index.ReplaceAllAsync(null!, default)).Throws<ArgumentNullException>();
    }
}
