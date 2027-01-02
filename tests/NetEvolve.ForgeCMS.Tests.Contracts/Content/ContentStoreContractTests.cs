namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;
using TUnit.Assertions.Enums;

/// <summary>
/// Contract every <see cref="IContentStore"/> implementation must pass. To run it against an implementation,
/// derive a concrete test class and override <see cref="CreateStore"/>; TUnit runs the inherited tests.
/// Each test gets a fresh, empty store.
/// </summary>
public abstract class ContentStoreContractTests
{
    private const string Docs = "docs";
    private const string Blog = "blog";
    private const string Manual = "manual";

    /// <summary>The folder of the <c>manual</c> collection; all other collections use their name as folder.</summary>
    protected const string ManualFolder = "content/manual";
    private static readonly DateTimeOffset Day = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets a value indicating whether the store under test enforces the relation between path and collection
    /// (<see langword="true"/>: it throws <see cref="ArgumentException"/> on a mismatch) or accepts any
    /// <see cref="ContentItem.Collection"/> value unchanged (<see langword="false"/>, the default).
    /// </summary>
    protected virtual bool EnforcesCollectionOfPath => false;

    /// <summary>
    /// Runs before each test and before <see cref="CreateStore"/>. A store configured from <c>forgecms.yaml</c>
    /// overrides it to set up the collections the suite uses: <c>docs</c> with a <c>{path}</c> URL pattern and
    /// <c>blog</c> with a <c>{slug}</c> URL pattern, both with the collection name as folder, and <c>manual</c> with a
    /// <c>{path}</c> URL pattern and the nested folder <see cref="ManualFolder"/> (the suite also
    /// queries the unknown collection <c>nothing</c>, which must not exist). The site has the languages <c>en</c>
    /// (default) and <c>de</c>, so that a store can derive the language of an item from its path.
    /// </summary>
    /// <param name="collections">The collection names to prepare.</param>
    /// <returns>A task that completes when the collections are ready.</returns>
    protected virtual ValueTask PrepareCollectionsAsync(IReadOnlyList<string> collections) => ValueTask.CompletedTask;

    /// <summary>Calls <see cref="PrepareCollectionsAsync"/> before each test.</summary>
    /// <returns>A task that completes when the collections are ready.</returns>
    [Before(HookType.Test)]
    public async Task PrepareAsync() => await PrepareCollectionsAsync([Docs, Blog, Manual]);

    /// <summary>Creates a fresh, empty store for one test.</summary>
    /// <returns>The store under test.</returns>
    protected abstract IContentStore CreateStore();

    [Test]
    public async Task Get_Missing_ReturnsNull()
    {
        var store = CreateStore();

        _ = await Assert.That(await store.GetAsync(new ContentPath("docs/none.md"), default)).IsNull();
    }

    [Test]
    public async Task Get_Existing_ReturnsSavedItem()
    {
        var store = CreateStore();
        var saved = await store.SaveAsync(Item(Docs, "a.md", "A", order: 1, body: "text"), null, default);

        var loaded = await store.GetAsync(saved.Path, default);

        _ = await Assert.That(loaded).IsNotNull();
        _ = await Assert.That(loaded!.Id).IsEqualTo(saved.Id);
        _ = await Assert.That(loaded.Collection).IsEqualTo(Docs);
        _ = await Assert.That(loaded.Title).IsEqualTo("A");
        _ = await Assert.That(loaded.Order).IsEqualTo(1);
        _ = await Assert.That(loaded.Body).IsEqualTo("text");
        _ = await Assert.That(loaded.Version).IsEqualTo(saved.Version);
    }

    // A store may leave out the body in query results (see IContentStore), but must not return a different one.
    [Test]
    public async Task Query_BodyIsEmptyOrComplete_GetReturnsBody()
    {
        var store = CreateStore();
        var saved = await store.SaveAsync(Item(Docs, "a.md", "A", order: 1, body: "text"), null, default);

        var listed = (await store.QueryAsync(new ContentQuery(Docs, 10), default)).Items.Single();

        _ = await Assert.That(listed.Body is "" or "text").IsTrue();
        _ = await Assert.That((await store.GetAsync(saved.Path, default))!.Body).IsEqualTo("text");
    }

    [Test]
    public async Task Query_ReturnsOnlyRequestedCollection()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "a.md", "A", order: 1), null, default);
        _ = await store.SaveAsync(Item(Docs, "b.md", "B", order: 2), null, default);
        _ = await store.SaveAsync(Item(Blog, "c.md", "C", order: 1), null, default);

        var result = await store.QueryAsync(new ContentQuery(Docs, 10), default);

        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
        _ = await Assert
            .That(result.Items.Select(i => i.Path.Value).Order().ToArray())
            .IsEquivalentTo(["docs/a.md", "docs/b.md"]);
    }

    [Test]
    public async Task Query_UnknownCollection_ReturnsEmpty()
    {
        var store = CreateStore();

        var result = await store.QueryAsync(new ContentQuery("nothing", 10), default);

        _ = await Assert.That(result.Items).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Query_ExcludesDraftsByDefault()
    {
        var store = CreateStore();
        await SeedDraftsAsync(store);

        var result = await store.QueryAsync(new ContentQuery(Docs, 10), default);

        _ = await Assert.That(result.Items.Select(i => i.Title).ToArray()).IsEquivalentTo(["Published"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Query_IncludeDrafts_ReturnsDrafts()
    {
        var store = CreateStore();
        await SeedDraftsAsync(store);

        var result = await store.QueryAsync(new ContentQuery(Docs, 10, IncludeDrafts: true), default);

        _ = await Assert
            .That(result.Items.Select(i => i.Title).Order().ToArray())
            .IsEquivalentTo(["Draft", "Published"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
    }

    [Test]
    public async Task Query_DefaultSort_IsOrderAscending()
    {
        var store = CreateStore();
        await SeedSortableAsync(store);

        var result = await store.QueryAsync(new ContentQuery(Docs, 10), default);

        _ = await Assert
            .That(Titles(result))
            .IsEquivalentTo(["Charlie", "Alpha", "Bravo"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Query_SortByOrderDescending()
    {
        var store = CreateStore();
        await SeedSortableAsync(store);

        var result = await store.QueryAsync(Sorted(ContentSortField.Order, SortDirection.Descending), default);

        _ = await Assert
            .That(Titles(result))
            .IsEquivalentTo(["Bravo", "Alpha", "Charlie"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Query_SortByDateAscending()
    {
        var store = CreateStore();
        await SeedSortableAsync(store);

        var result = await store.QueryAsync(Sorted(ContentSortField.Date, SortDirection.Ascending), default);

        _ = await Assert
            .That(Titles(result))
            .IsEquivalentTo(["Bravo", "Charlie", "Alpha"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Query_SortByDateDescending()
    {
        var store = CreateStore();
        await SeedSortableAsync(store);

        var result = await store.QueryAsync(Sorted(ContentSortField.Date, SortDirection.Descending), default);

        _ = await Assert
            .That(Titles(result))
            .IsEquivalentTo(["Alpha", "Charlie", "Bravo"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Query_SortByTitleAscending()
    {
        var store = CreateStore();
        await SeedSortableAsync(store);

        var result = await store.QueryAsync(Sorted(ContentSortField.Title, SortDirection.Ascending), default);

        _ = await Assert
            .That(Titles(result))
            .IsEquivalentTo(["Alpha", "Bravo", "Charlie"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Query_SortByTitleDescending()
    {
        var store = CreateStore();
        await SeedSortableAsync(store);

        var result = await store.QueryAsync(Sorted(ContentSortField.Title, SortDirection.Descending), default);

        _ = await Assert
            .That(Titles(result))
            .IsEquivalentTo(["Charlie", "Bravo", "Alpha"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Query_Paging_SplitsSortedResultIntoPages()
    {
        var store = CreateStore();
        for (var i = 1; i <= 5; i++)
        {
            _ = await store.SaveAsync(Item(Docs, $"p{i}.md", $"P{i}", order: i), null, default);
        }

        var page1 = await store.QueryAsync(new ContentQuery(Docs, 2, Page: 1), default);
        var page2 = await store.QueryAsync(new ContentQuery(Docs, 2, Page: 2), default);
        var page3 = await store.QueryAsync(new ContentQuery(Docs, 2, Page: 3), default);

        _ = await Assert.That(Titles(page1)).IsEquivalentTo(["P1", "P2"], CollectionOrdering.Matching);
        _ = await Assert.That(Titles(page2)).IsEquivalentTo(["P3", "P4"], CollectionOrdering.Matching);
        _ = await Assert.That(Titles(page3)).IsEquivalentTo(["P5"], CollectionOrdering.Matching);
        foreach (var (page, number) in new[] { (page1, 1), (page2, 2), (page3, 3) })
        {
            _ = await Assert.That(page.TotalCount).IsEqualTo(5);
            _ = await Assert.That(page.Page).IsEqualTo(number);
            _ = await Assert.That(page.PageSize).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Query_EqualSortValues_FallBackToPathOrdinalAscending()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "c.md", "Same", order: 1, date: Day), null, default);
        _ = await store.SaveAsync(Item(Docs, "a.md", "same", order: 1, date: Day), null, default);
        _ = await store.SaveAsync(Item(Docs, "B.md", "SAME", order: 1, date: Day), null, default);

        foreach (var field in Enum.GetValues<ContentSortField>())
        {
            foreach (var direction in Enum.GetValues<SortDirection>())
            {
                var result = await store.QueryAsync(Sorted(field, direction), default);

                _ = await Assert
                    .That(Paths(result))
                    .IsEquivalentTo(["docs/B.md", "docs/a.md", "docs/c.md"], CollectionOrdering.Matching);
            }
        }
    }

    [Test]
    public async Task Query_MissingSortValue_ComesLastInBothDirectionsOrderedByPath()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "z.md", "Z", order: 1, date: Day), null, default);
        _ = await store.SaveAsync(Item(Docs, "y.md", "Y", order: 2, date: Day.AddDays(1)), null, default);
        _ = await store.SaveAsync(Item(Docs, "n2.md", "N2"), null, default);
        _ = await store.SaveAsync(Item(Docs, "n1.md", "N1"), null, default);

        foreach (var field in new[] { ContentSortField.Order, ContentSortField.Date })
        {
            var ascending = await store.QueryAsync(Sorted(field, SortDirection.Ascending), default);
            var descending = await store.QueryAsync(Sorted(field, SortDirection.Descending), default);

            _ = await Assert
                .That(Paths(ascending))
                .IsEquivalentTo(["docs/z.md", "docs/y.md", "docs/n1.md", "docs/n2.md"], CollectionOrdering.Matching);
            _ = await Assert
                .That(Paths(descending))
                .IsEquivalentTo(["docs/y.md", "docs/z.md", "docs/n1.md", "docs/n2.md"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Query_PageBeyondEnd_ReturnsEmptyItemsWithRealTotalCount()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "a.md", "A", order: 1), null, default);
        _ = await store.SaveAsync(Item(Docs, "b.md", "B", order: 2), null, default);
        _ = await store.SaveAsync(Item(Docs, "c.md", "C", order: 3), null, default);

        var result = await store.QueryAsync(new ContentQuery(Docs, 2, Page: 5), default);

        _ = await Assert.That(result.Items).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(3);
        _ = await Assert.That(result.Page).IsEqualTo(5);
        _ = await Assert.That(result.PageSize).IsEqualTo(2);
    }

    // The folder filter follows the overview rules. The suite expects "docs" to have a {path} URL pattern and
    // "blog" a {slug} URL pattern.
    [Test]
    public async Task Query_FolderInPathCollection_ListsPagesDirectlyInFolderAndSubFolderIndexPages()
    {
        var store = CreateStore();
        await SeedFolderTreeAsync(store);

        var result = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: new ContentPath("docs/guide")), default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["docs/guide/a.md", "docs/guide/sub/index.md"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
    }

    [Test]
    public async Task Query_FolderIsCollectionRoot_ListsTopLevelPagesAndFolderIndexPages()
    {
        var store = CreateStore();
        await SeedFolderTreeAsync(store);

        var result = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: new ContentPath("docs")), default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["docs/top.md", "docs/other/index.md"]);
    }

    [Test]
    public async Task Query_FolderOfSubSection_ListsItsOwnPagesButNotDeeperOnes()
    {
        var store = CreateStore();
        await SeedFolderTreeAsync(store);

        var result = await store.QueryAsync(
            new ContentQuery(Docs, 50, Folder: new ContentPath("docs/guide/sub")),
            default
        );

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["docs/guide/sub/index.md", "docs/guide/sub/other.md"]);
    }

    // The folder is language neutral (see ContentQuery): language folders and suffixes do not count.
    [Test]
    public async Task Query_FolderOfLocalizedPaths_MatchesTheLanguageNeutralFolder()
    {
        var store = CreateStore();
        string[] listed =
        [
            "docs/guide/a.md",
            "de/docs/guide/b.md",
            "docs/guide/c.de.md",
            "docs/guide/sub/index.de.md",
            "de/docs/guide/other/index.md",
        ];
        // The last path is deeper than the folder and must not be listed.
        foreach (var path in listed.Append("de/docs/guide/sub/x.md"))
        {
            var item = Item(Docs, "x.md", path) with
            {
                Path = new ContentPath(path),
                Language = listed.Take(1).Contains(path) ? "en" : "de",
            };
            _ = await store.SaveAsync(item, null, default);
        }

        var folder = new ContentPath("docs/guide");
        var result = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: folder), default);
        var german = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: folder, Language: "de"), default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(listed);
        _ = await Assert.That(result.TotalCount).IsEqualTo(listed.Length);
        _ = await Assert.That(Paths(german)).IsEquivalentTo(listed.Skip(1));
    }

    [Test]
    public async Task Query_FolderInSlugCollection_ListsLocalizedPaths()
    {
        var store = CreateStore();
        string[] listed = ["blog/a.md", "de/blog/2027/b.md", "blog/c.de.md"];
        foreach (var path in listed)
        {
            var item = Item(Blog, "x.md", path) with { Path = new ContentPath(path) };
            _ = await store.SaveAsync(item, null, default);
        }

        var root = await store.QueryAsync(new ContentQuery(Blog, 50, Folder: new ContentPath("blog")), default);

        _ = await Assert.That(Paths(root)).IsEquivalentTo(listed);
    }

    [Test]
    public async Task Query_FolderKeepsDraftFilterAndPaging()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "g/a.md", "A", order: 1), null, default);
        _ = await store.SaveAsync(Item(Docs, "g/b.md", "B", order: 2, draft: true), null, default);
        _ = await store.SaveAsync(Item(Docs, "g/c.md", "C", order: 3), null, default);
        var folder = new ContentPath("docs/g");

        var published = await store.QueryAsync(new ContentQuery(Docs, 1, Page: 2, Folder: folder), default);
        var all = await store.QueryAsync(new ContentQuery(Docs, 10, IncludeDrafts: true, Folder: folder), default);

        _ = await Assert.That(Paths(published)).IsEquivalentTo(["docs/g/c.md"]);
        _ = await Assert.That(published.TotalCount).IsEqualTo(2);
        _ = await Assert.That(all.TotalCount).IsEqualTo(3);
    }

    [Test]
    public async Task Query_FolderAboveNestedPathCollection_DoesNotListItsIndexPage()
    {
        var store = CreateStore();
        foreach (var file in new[] { "index.md", "a.md", "sub/index.md" })
        {
            _ = await store.SaveAsync(
                Item(Manual, file, file) with
                {
                    Path = new ContentPath($"{ManualFolder}/{file}"),
                },
                null,
                default
            );
        }

        var german = Item(Manual, "index.md", "de") with
        {
            Path = new ContentPath($"de/{ManualFolder}/index.md"),
            Language = "de",
        };
        _ = await store.SaveAsync(german, null, default);

        var above = await store.QueryAsync(new ContentQuery(Manual, 50, Folder: new ContentPath("content")), default);
        var root = await store.QueryAsync(new ContentQuery(Manual, 50, Folder: new ContentPath(ManualFolder)), default);

        _ = await Assert.That(above.Items).IsEmpty();
        _ = await Assert.That(root.TotalCount).IsEqualTo(4);
    }

    [Test]
    public async Task Query_FolderOutsideCollectionOrUnknown_ReturnsEmpty()
    {
        var store = CreateStore();
        await SeedFolderTreeAsync(store);

        var other = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: new ContentPath("blog")), default);
        var unknown = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: new ContentPath("docs/none")), default);

        _ = await Assert.That(other.Items).IsEmpty();
        _ = await Assert.That(unknown.Items).IsEmpty();
    }

    [Test]
    public async Task Query_FolderInSlugCollection_RootListsEveryPageAtAnyDepth()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Blog, "2027/a.md", "A", order: 1), null, default);
        _ = await store.SaveAsync(Item(Blog, "b.md", "B", order: 2), null, default);
        _ = await store.SaveAsync(Item(Blog, "c/index.md", "C", order: 3), null, default);
        _ = await store.SaveAsync(Item(Blog, "_index.md", "Section", order: 4), null, default);

        var root = await store.QueryAsync(new ContentQuery(Blog, 50, Folder: new ContentPath("blog")), default);
        var sub = await store.QueryAsync(new ContentQuery(Blog, 50, Folder: new ContentPath("blog/2027")), default);

        _ = await Assert.That(Paths(root)).IsEquivalentTo(["blog/2027/a.md", "blog/b.md", "blog/c/index.md"]);
        _ = await Assert.That(sub.Items).IsEmpty();
    }

    [Test]
    public async Task Query_FolderFilter_NeverReturnsSectionFiles()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "g/_index.md", "Section"), null, default);
        _ = await store.SaveAsync(Item(Docs, "g/_draftnote.md", "Note"), null, default);
        _ = await store.SaveAsync(Item(Docs, "g/a.md", "A"), null, default);

        var result = await store.QueryAsync(new ContentQuery(Docs, 50, Folder: new ContentPath("docs/g")), default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["docs/g/a.md"]);
    }

    [Test]
    public async Task Query_WithoutFolder_StillReturnsWholeCollection()
    {
        var store = CreateStore();
        await SeedFolderTreeAsync(store);

        var result = await store.QueryAsync(new ContentQuery(Docs, 50), default);

        _ = await Assert.That(result.TotalCount).IsGreaterThanOrEqualTo(7);
    }

    [Test]
    public async Task Query_SortByTitle_IgnoresCase()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "1.md", "charlie"), null, default);
        _ = await store.SaveAsync(Item(Docs, "2.md", "Bravo"), null, default);
        _ = await store.SaveAsync(Item(Docs, "3.md", "alpha"), null, default);

        var ascending = await store.QueryAsync(Sorted(ContentSortField.Title, SortDirection.Ascending), default);
        var descending = await store.QueryAsync(Sorted(ContentSortField.Title, SortDirection.Descending), default);

        _ = await Assert
            .That(Titles(ascending))
            .IsEquivalentTo(["alpha", "Bravo", "charlie"], CollectionOrdering.Matching);
        _ = await Assert
            .That(Titles(descending))
            .IsEquivalentTo(["charlie", "Bravo", "alpha"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Save_NullExpectedVersionOnExistingPath_ThrowsConflictAndKeepsStoredItem()
    {
        var store = CreateStore();
        var first = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);

        var ex = await Assert
            .That(async () => await store.SaveAsync(Item(Docs, "a.md", "Other"), null, default))
            .Throws<ContentConflictException>();

        _ = await Assert.That(ex!.Path).IsEqualTo(first.Path);
        var stored = await store.GetAsync(first.Path, default);
        _ = await Assert.That(stored!.Title).IsEqualTo("A");
        _ = await Assert.That(stored.Version).IsEqualTo(first.Version);
    }

    [Test]
    public async Task Save_ItemVersionDiffersFromExpectedVersion_ThrowsArgumentExceptionBeforeAnyOtherCheck()
    {
        var store = CreateStore();
        var first = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);
        var other = new ContentVersion("other");

        // Existing item, stale expected version: the argument check wins over the conflict check.
        _ = await Assert
            .That(async () => await store.SaveAsync(first with { Version = other }, first.Version, default))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await store.SaveAsync(first with { Version = null }, first.Version, default))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await store.SaveAsync(first with { Version = first.Version }, null, default))
            .Throws<ArgumentException>();

        // Missing item: the argument check wins over the not-found check.
        _ = await Assert
            .That(async () => await store.SaveAsync(Item(Docs, "new.md", "N") with { Version = other }, null, default))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await store.SaveAsync(Item(Docs, "new.md", "N"), new ContentVersion("v1"), default))
            .Throws<ArgumentException>();

        var stored = await store.GetAsync(first.Path, default);
        _ = await Assert.That(stored!.Version).IsEqualTo(first.Version);
        _ = await Assert.That(await store.GetAsync(new ContentPath("docs/new.md"), default)).IsNull();
    }

    [Test]
    public async Task Save_CollectionDiffersFromPath_AcceptingStore_ReturnsValueUnchanged()
    {
        if (EnforcesCollectionOfPath)
        {
            Skip.Test("The store derives the collection from the path.");
        }

        var store = CreateStore();
        var item = Item(Docs, "a.md", "A", order: 1) with { Path = new ContentPath("blog/a.md") };

        var saved = await store.SaveAsync(item, null, default);

        _ = await Assert.That(saved.Collection).IsEqualTo(Docs);
        _ = await Assert.That((await store.GetAsync(new ContentPath("blog/a.md"), default))!.Id).IsEqualTo(saved.Id);
        _ = await Assert.That((await store.QueryAsync(new ContentQuery(Docs, 10), default)).TotalCount).IsEqualTo(1);
        _ = await Assert.That((await store.QueryAsync(new ContentQuery(Blog, 10), default)).TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Save_CollectionDiffersFromPath_EnforcingStore_ThrowsArgumentException()
    {
        if (!EnforcesCollectionOfPath)
        {
            Skip.Test("The store accepts any collection value.");
        }

        var store = CreateStore();
        var item = Item(Docs, "a.md", "A", order: 1) with { Path = new ContentPath("blog/a.md") };

        _ = await Assert.That(async () => await store.SaveAsync(item, null, default)).Throws<ArgumentException>();

        _ = await Assert.That(await store.GetAsync(new ContentPath("blog/a.md"), default)).IsNull();
    }

    [Test]
    public async Task Save_New_AssignsVersion()
    {
        var store = CreateStore();

        var saved = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);

        _ = await Assert.That(saved.Version).IsNotNull();
        _ = await Assert.That((await store.GetAsync(saved.Path, default))!.Version).IsEqualTo(saved.Version);
    }

    [Test]
    public async Task Save_MatchingVersion_UpdatesAndChangesVersion()
    {
        var store = CreateStore();
        var first = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);

        var second = await store.SaveAsync(first with { Title = "A2" }, first.Version, default);

        _ = await Assert.That(second.Title).IsEqualTo("A2");
        _ = await Assert.That(second.Version).IsNotNull();
        _ = await Assert.That(second.Version).IsNotEqualTo(first.Version);
        _ = await Assert.That((await store.GetAsync(first.Path, default))!.Title).IsEqualTo("A2");
    }

    [Test]
    public async Task Save_StaleVersion_ThrowsConflictAndKeepsStoredItem()
    {
        var store = CreateStore();
        var first = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);
        var second = await store.SaveAsync(first with { Title = "A2" }, first.Version, default);

        var ex = await Assert
            .That(async () => await store.SaveAsync(first with { Title = "A3" }, first.Version, default))
            .Throws<ContentConflictException>();

        _ = await Assert.That(ex!.Path).IsEqualTo(first.Path);
        var stored = await store.GetAsync(first.Path, default);
        _ = await Assert.That(stored!.Title).IsEqualTo("A2");
        _ = await Assert.That(stored.Version).IsEqualTo(second.Version);
    }

    [Test]
    public async Task Save_MissingItemWithExpectedVersion_ThrowsNotFound()
    {
        var store = CreateStore();

        var ex = await Assert
            .That(async () =>
                await store.SaveAsync(
                    Item(Docs, "a.md", "A") with
                    {
                        Version = new ContentVersion("v1"),
                    },
                    new ContentVersion("v1"),
                    default
                )
            )
            .Throws<ContentNotFoundException>();

        _ = await Assert.That(ex!.Path).IsEqualTo(new ContentPath("docs/a.md"));
        _ = await Assert.That(await store.GetAsync(new ContentPath("docs/a.md"), default)).IsNull();
    }

    [Test]
    public async Task Delete_MatchingVersion_RemovesItem()
    {
        var store = CreateStore();
        var saved = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);

        await store.DeleteAsync(saved.Path, saved.Version!.Value, default);

        _ = await Assert.That(await store.GetAsync(saved.Path, default)).IsNull();
        _ = await Assert.That((await store.QueryAsync(new ContentQuery(Docs, 10), default)).TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Delete_StaleVersion_ThrowsConflictAndKeepsItem()
    {
        var store = CreateStore();
        var first = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);
        _ = await store.SaveAsync(first with { Title = "A2" }, first.Version, default);

        _ = await Assert
            .That(async () => await store.DeleteAsync(first.Path, first.Version!.Value, default))
            .Throws<ContentConflictException>();

        _ = await Assert.That(await store.GetAsync(first.Path, default)).IsNotNull();
    }

    [Test]
    public async Task Delete_Missing_ThrowsNotFound()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () =>
                await store.DeleteAsync(new ContentPath("docs/none.md"), new ContentVersion("v1"), default)
            )
            .Throws<ContentNotFoundException>();
    }

    [Test]
    public async Task Save_OwnerId_RoundTripsThroughGetAndQuery()
    {
        var store = CreateStore();
        var saved = await store.SaveAsync(Item(Docs, "a.md", "A") with { OwnerId = "user-1" }, null, default);

        var loaded = await store.GetAsync(saved.Path, default);
        var queried = (await store.QueryAsync(new ContentQuery(Docs, 10), default)).Items.Single();

        _ = await Assert.That(saved.OwnerId).IsEqualTo("user-1");
        _ = await Assert.That(loaded!.OwnerId).IsEqualTo("user-1");
        _ = await Assert.That(queried.OwnerId).IsEqualTo("user-1");
    }

    [Test]
    public async Task Save_UpdateKeepsOwnerIdOfTheSavedItem()
    {
        var store = CreateStore();
        var first = await store.SaveAsync(Item(Docs, "a.md", "A") with { OwnerId = "user-1" }, null, default);

        var second = await store.SaveAsync(first with { Title = "B" }, first.Version, default);

        _ = await Assert.That((await store.GetAsync(second.Path, default))!.OwnerId).IsEqualTo("user-1");
    }

    [Test]
    public async Task Get_ItemWithoutOwner_HasNoOwnerId()
    {
        var store = CreateStore();
        var saved = await store.SaveAsync(Item(Docs, "a.md", "A"), null, default);

        _ = await Assert.That((await store.GetAsync(saved.Path, default))!.OwnerId).IsNull();
    }

    [Test]
    public async Task Query_OwnerFilter_ReturnsOnlyItemsOfThatOwner()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "a.md", "A") with { OwnerId = "user-1" }, null, default);
        _ = await store.SaveAsync(Item(Docs, "b.md", "B") with { OwnerId = "user-2" }, null, default);
        _ = await store.SaveAsync(Item(Docs, "c.md", "C"), null, default);
        _ = await store.SaveAsync(Item(Docs, "d.md", "D") with { OwnerId = "USER-1" }, null, default);

        var own = await store.QueryAsync(new ContentQuery(Docs, 10, OwnerId: "user-1"), default);
        var none = await store.QueryAsync(new ContentQuery(Docs, 10, OwnerId: "user-9"), default);
        var all = await store.QueryAsync(new ContentQuery(Docs, 10), default);

        _ = await Assert.That(Paths(own)).IsEquivalentTo(["docs/a.md"]);
        _ = await Assert.That(own.TotalCount).IsEqualTo(1);
        _ = await Assert.That(none.TotalCount).IsEqualTo(0);
        _ = await Assert.That(all.TotalCount).IsEqualTo(4);
    }

    [Test]
    public async Task Query_OwnerFilter_CombinesWithDraftFilter()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "a.md", "A", draft: true) with { OwnerId = "user-1" }, null, default);
        _ = await store.SaveAsync(Item(Docs, "b.md", "B") with { OwnerId = "user-1" }, null, default);

        var withoutDrafts = await store.QueryAsync(new ContentQuery(Docs, 10, OwnerId: "user-1"), default);
        var withDrafts = await store.QueryAsync(
            new ContentQuery(Docs, 10, IncludeDrafts: true, OwnerId: "user-1"),
            default
        );

        _ = await Assert.That(Paths(withoutDrafts)).IsEquivalentTo(["docs/b.md"]);
        _ = await Assert.That(withDrafts.TotalCount).IsEqualTo(2);
    }

    // The stores either derive the language from the path or keep the given one, so both always agree here.
    [Test]
    public async Task Query_LanguageFilter_ReturnsOnlyItemsOfThatLanguage()
    {
        var store = CreateStore();
        _ = await store.SaveAsync(Item(Docs, "a.md", "A") with { Language = "en" }, null, default);
        _ = await store.SaveAsync(Item(Docs, "a.de.md", "A de") with { Language = "de" }, null, default);
        var folder = Item(Docs, "b.md", "B de") with { Path = new ContentPath("de/docs/b.md"), Language = "de" };
        _ = await store.SaveAsync(folder, null, default);

        var german = await store.QueryAsync(new ContentQuery(Docs, 10, Language: "de"), default);
        var second = await store.QueryAsync(new ContentQuery(Docs, 1, Page: 2, Language: "de"), default);
        var english = await store.QueryAsync(new ContentQuery(Docs, 10, Language: "en"), default);
        var french = await store.QueryAsync(new ContentQuery(Docs, 10, Language: "fr"), default);
        var all = await store.QueryAsync(new ContentQuery(Docs, 10), default);

        _ = await Assert.That(Paths(german)).IsEquivalentTo(["docs/a.de.md", "de/docs/b.md"]);
        _ = await Assert.That(german.TotalCount).IsEqualTo(2);
        _ = await Assert.That(second.Items.Count).IsEqualTo(1);
        _ = await Assert.That(second.TotalCount).IsEqualTo(2);
        _ = await Assert.That(Paths(english)).IsEquivalentTo(["docs/a.md"]);
        _ = await Assert.That(french.TotalCount).IsEqualTo(0);
        _ = await Assert.That(all.TotalCount).IsEqualTo(3);
    }

    private static ContentItem Item(
        string collection,
        string file,
        string title,
        int? order = null,
        DateTimeOffset? date = null,
        bool draft = false,
        string body = ""
    ) =>
        new()
        {
            Id = ContentId.New(),
            Collection = collection,
            Path = new ContentPath($"{collection}/{file}"),
            Title = title,
            Order = order,
            Date = date,
            Draft = draft,
            Body = body,
        };

    private static ContentQuery Sorted(ContentSortField field, SortDirection direction) =>
        new(Docs, 10, Sort: new ContentSort(field, direction));

    private static string[] Paths(PagedResult<ContentItem> result) => [.. result.Items.Select(i => i.Path.Value)];

    private static string[] Titles(PagedResult<ContentItem> result) => [.. result.Items.Select(i => i.Title)];

    // Distinct values for every sort field: Order Charlie < Alpha < Bravo, Date Bravo < Charlie < Alpha, Title Alpha < Bravo < Charlie.
    // The languages of the suite are en (default) and de. A file whose folder and suffix disagree is never served.
    [Test]
    [Arguments("de/docs/a.en.md")]
    [Arguments("en/docs/a.de.md")]
    public async Task Save_LanguageFolderDisagreesWithSuffix_Throws(string path)
    {
        var store = CreateStore();

        _ = await Assert.That(async () => await store.SaveAsync(At(path), null, default)).Throws<ArgumentException>();

        _ = await Assert.That(await store.GetAsync(new ContentPath(path), default)).IsNull();
    }

    // Two files of one language and page are both left out by a scan, so the second one is not written.
    [Test]
    [Arguments("docs/a.de.md", "de/docs/a.md")]
    [Arguments("de/docs/a.md", "docs/a.de.md")]
    [Arguments("de/docs/a.de.md", "docs/a.de.md")]
    [Arguments("docs/a.md", "docs/a.en.md")]
    [Arguments("en/docs/a.md", "docs/a.md")]
    [Arguments("docs/sub/a.de.md", "de/docs/sub/a.md")]
    public async Task Save_SecondFileOfOnePageAndLanguage_Throws(string first, string second)
    {
        var store = CreateStore();
        var saved = await store.SaveAsync(At(first), null, default);

        _ = await Assert
            .That(async () => await store.SaveAsync(At(second), null, default))
            .Throws<ContentConflictException>();

        _ = await Assert.That(await store.GetAsync(new ContentPath(second), default)).IsNull();
        _ = await Assert.That((await store.GetAsync(saved.Path, default))!.Version).IsEqualTo(saved.Version);
    }

    [Test]
    public async Task Save_OtherLanguagesAndPages_AreAllowed()
    {
        var store = CreateStore();
        foreach (var path in new[] { "docs/a.md", "docs/a.de.md", "docs/ab.md", "docs/sub/a.md", "de/docs/ab.md" })
        {
            _ = await store.SaveAsync(At(path), null, default);
        }

        var first = (await store.GetAsync(new ContentPath("docs/a.de.md"), default))!;
        var updated = await store.SaveAsync(first with { Title = "Again" }, first.Version, default);

        _ = await Assert.That(updated.Version).IsNotEqualTo(first.Version);
        _ = await Assert.That((await store.QueryAsync(new ContentQuery(Docs, 10), default)).TotalCount).IsEqualTo(5);
    }

    private static ContentItem At(string path) => Item(Docs, "x.md", "X") with { Path = new ContentPath(path) };

    private static async Task SeedSortableAsync(IContentStore store)
    {
        _ = await store.SaveAsync(
            Item(Docs, "a.md", "Alpha", 2, new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)),
            null,
            default
        );
        _ = await store.SaveAsync(
            Item(Docs, "b.md", "Bravo", 3, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            null,
            default
        );
        _ = await store.SaveAsync(
            Item(Docs, "c.md", "Charlie", 1, new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero)),
            null,
            default
        );
    }

    private static async Task SeedDraftsAsync(IContentStore store)
    {
        _ = await store.SaveAsync(Item(Docs, "pub.md", "Published", 1), null, default);
        _ = await store.SaveAsync(Item(Docs, "draft.md", "Draft", 2, draft: true), null, default);
    }

    private static async Task SeedFolderTreeAsync(IContentStore store)
    {
        foreach (
            var file in new[]
            {
                "top.md",
                "other/index.md",
                "guide/a.md",
                "guide/_index.md",
                "guide/sub/index.md",
                "guide/sub/other.md",
                "guide/sub/deep/x.md",
            }
        )
        {
            _ = await store.SaveAsync(Item(Docs, file, file), null, default);
        }
    }
}
