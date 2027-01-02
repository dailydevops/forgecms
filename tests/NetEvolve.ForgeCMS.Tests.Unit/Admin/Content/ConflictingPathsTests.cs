namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

/// <summary>
/// Rows that already conflict in the store: a second file of one page and language, and a path whose language folder and
/// suffix disagree. The store refuses every save of them; the admin says why.
/// </summary>
public class ConflictingPathsTests
{
    private const string Claimed = "Not saved: another file already holds this page in the same language.";
    private const string Disagree =
        "Not saved: the language folder and the file suffix of this path name different languages.";

    private const string ClaimedPath = "blog/a.de.md";
    private const string DisagreeingPath = "de/blog/a.en.md";

    private static (ContentTestHost Host, RefusingStore Store) NewHost(string path)
    {
        var host = new ContentTestHost();
        var store = new RefusingStore(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "blog",
                Path = new ContentPath(path),
                Title = "Alpha",
                Draft = true,
                Body = "Body",
                Version = new ContentVersion("v1"),
            }
        );
        _ = host.Context.Services.AddSingleton<IContentStore>(store);
        _ = host.Context.Services.AddSingleton<ISiteConfigurationProvider, LanguageSite>();
        return (host, store);
    }

    private static IRenderedComponent<ContentEditPage> Edit(ContentTestHost host, string path) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, path).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    [Test]
    [Arguments(ClaimedPath, Claimed)]
    [Arguments(DisagreeingPath, Disagree)]
    public async Task Save_RefusedRow_ShowsWhy_WithoutADialog(string path, string message)
    {
        var (host, _) = NewHost(path);
        using var _h = host;
        var cut = Edit(host, path);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).StartsWith(message);
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
    }

    [Test]
    public async Task Overwrite_OfAClaimedRow_ClosesTheDialog_AndShowsWhy()
    {
        var (host, store) = NewHost(ClaimedPath);
        using var _h = host;
        var cut = Edit(host, ClaimedPath);
        store.Item = store.Item with { Version = new ContentVersion("v2") };
        await cut.Find("form").SubmitAsync();
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(1);

        await cut.FindAll("button").Single(b => b.TextContent == "Overwrite").ClickAsync();
        await cut.FindAll("button").Single(b => b.TextContent == "Yes, overwrite").ClickAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).StartsWith(Claimed);
    }

    [Test]
    [Arguments(ClaimedPath, Claimed)]
    [Arguments(DisagreeingPath, Disagree)]
    public async Task ToggleInTheList_OfARefusedRow_ShowsWhy(string path, string message)
    {
        var (host, _) = NewHost(path);
        using var _h = host;
        var cut = host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, "blog"));

        await cut.Find("tbody button").ClickAsync();

        _ = await Assert.That(cut.Find("[role=status]").TextContent).StartsWith(message);
    }

    [Test]
    [Arguments(ClaimedPath, Claimed)]
    [Arguments(DisagreeingPath, Disagree)]
    public async Task ReviewAction_OnARefusedRow_ShowsWhy(string path, string message)
    {
        var (host, _) = NewHost(path);
        using var _h = host;
        var cut = Edit(host, path);
        await cut.Find("#publish-at").ChangeAsync(new() { Value = "2099-01-01T00:00" });

        await cut.Find("#schedule").ClickAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).StartsWith(message);
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
    }

    [Test]
    [Arguments(ClaimedPath, "approve", Claimed)]
    [Arguments(ClaimedPath, "reject", Claimed)]
    [Arguments(DisagreeingPath, "approve", Disagree)]
    [Arguments(DisagreeingPath, "reject", Disagree)]
    public async Task ReviewDecision_OnARefusedRow_ShowsWhy(string path, string action, string message)
    {
        var (host, store) = NewHost(path);
        using var _h = host;
        store.Item = store.Item with { Metadata = new Dictionary<string, object?> { ["status"] = "review" } };
        var cut = Edit(host, path);

        await cut.Find($"#{action}").ClickAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).StartsWith(message);
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
    }

    [Test]
    [Arguments(ClaimedPath, Claimed)]
    [Arguments(DisagreeingPath, Disagree)]
    public async Task Restore_OfARefusedRow_ShowsWhy(string path, string message)
    {
        var (host, store) = NewHost(path);
        using var _h = host;
        var revisions = new InMemoryContentRevisionStore();
        revisions.Capture(store.Item);
        _ = host.Context.Services.AddSingleton<IContentRevisionStore>(revisions);
        var cut = Edit(host, path);
        await cut.Find("[data-revision]").ClickAsync();

        await cut.Find("#history-restore").ClickAsync();

        _ = await Assert.That(cut.Find("section [role=alert]").TextContent).StartsWith(message);
    }

    private sealed class RefusingStore(ContentItem item) : IContentStore
    {
        public ContentItem Item { get; set; } = item;

        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) =>
            ValueTask.FromResult<ContentItem?>(path == Item.Path ? Item : null);

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            ValueTask.FromResult(new PagedResult<ContentItem>([Item], 1, query.Page, query.PageSize));

        // As the stores do: a path with two languages is refused outright, every other save as a conflict.
        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) =>
            item.Path.Value == DisagreeingPath
                ? throw new ArgumentException("Synthetic refusal.", nameof(item))
                : throw new ContentConflictException(item.Path);

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
