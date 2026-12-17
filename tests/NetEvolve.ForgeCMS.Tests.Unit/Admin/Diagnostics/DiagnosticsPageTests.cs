namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Diagnostics;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

public class DiagnosticsPageTests
{
    private sealed class FakeDiagnostics(IReadOnlyList<ContentDiagnosticEntry> entries, int dropped = 0)
        : IContentDiagnostics
    {
        public int DroppedCount { get; } = dropped;

        public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null) => entries;
    }

    private static ContentDiagnosticEntry Entry(
        string path,
        string code = "BrokenInternalLink",
        int? line = null,
        int? column = null,
        string message = "Synthetic message"
    ) => new(ContentDiagnosticSeverity.Warning, code, path, line, column, message);

    private static ContentTestHost Host(IReadOnlyList<ContentDiagnosticEntry> entries, int dropped = 0)
    {
        var host = new ContentTestHost();
        _ = host.Context.Services.AddSingleton<IContentDiagnostics>(new FakeDiagnostics(entries, dropped));
        return host;
    }

    [Test]
    public async Task Render_NoEntries_ShowsEmptyStateAndNoTable()
    {
        using var host = Host([]);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.Markup).Contains("No diagnostics.");
        _ = await Assert.That(cut.FindAll("table")).IsEmpty();
        _ = await Assert.That(cut.FindAll("p[role=status]")).IsEmpty();
    }

    [Test]
    public async Task Render_Entries_ShowsAllColumnsWithTableSemantics()
    {
        using var host = Host([
            Entry("blog/a.md", "IgnoredFile", 3, 7, "Text one"),
            Entry("x.md", line: 5, message: "Text two"),
        ]);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.Find("caption").TextContent).Contains("2 entries");
        _ = await Assert.That(cut.FindAll("th[scope=col]").Count).IsEqualTo(6);
        var cells = cut.FindAll("tbody tr")[0].QuerySelectorAll("td").Select(c => c.TextContent.Trim()).ToArray();
        _ = await Assert.That(cells[0]).IsEqualTo("Warning");
        _ = await Assert.That(cells[1]).IsEqualTo("IgnoredFile");
        _ = await Assert.That(cells[2]).IsEqualTo("blog/a.md");
        _ = await Assert.That(cells[3]).IsEqualTo("3:7");
        _ = await Assert.That(cells[4]).IsEqualTo("Text one");
        var second = cut.FindAll("tbody tr")[1].QuerySelectorAll("td")[3].TextContent;
        _ = await Assert.That(second).IsEqualTo("5");
    }

    [Test]
    [Arguments(null, null, "")]
    [Arguments(null, 4, ":4")]
    [Arguments(2, null, "2")]
    [Arguments(2, 4, "2:4")]
    public async Task Render_Position_ShowsLineAndColumnWhenPresent(int? line, int? column, string expected)
    {
        using var host = Host([Entry("a.md", line: line, column: column)]);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("tbody td")[3].TextContent).IsEqualTo(expected);
    }

    [Test]
    public async Task Render_DroppedCount_ShownOnlyWhenGreaterThanZero()
    {
        using var none = Host([Entry("a.md")]);
        using var some = Host([Entry("a.md")], 12);

        var without = none.Context.Render<DiagnosticsPage>();
        var with = some.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(without.Markup).DoesNotContain("dropped");
        _ = await Assert.That(with.Find("p[role=status]").TextContent).Contains("12 further entries were dropped");
    }

    [Test]
    public async Task Render_DroppedCountWithoutEntries_StillShown()
    {
        using var host = Host([], 3);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.Markup).Contains("3 further entries were dropped");
        _ = await Assert.That(cut.Markup).Contains("No diagnostics.");
    }

    [Test]
    public async Task Render_UnsortedInput_IsSortedByFileLineColumnCode()
    {
        using var host = Host([
            Entry("b.md", "A", 1, 1),
            Entry("a.md", "B", 2, 1),
            Entry("a.md", "A", 2, 1),
            Entry("a.md", "A", 1, 9),
            Entry("a.md", "A", 1, 2),
            Entry("a.md", "Z"),
        ]);

        var cut = host.Context.Render<DiagnosticsPage>();

        var order = cut.FindAll("tbody tr")
            .Select(r =>
            {
                var td = r.QuerySelectorAll("td");
                return $"{td[2].TextContent} {td[3].TextContent} {td[1].TextContent}";
            })
            .ToArray();
        _ = await Assert
            .That(string.Join('|', order))
            .IsEqualTo("a.md  Z|a.md 1:2 A|a.md 1:9 A|a.md 2:1 A|a.md 2:1 B|b.md 1:1 A");
        _ = await Assert.That(order[0]).IsEqualTo("a.md  Z");
        _ = await Assert.That(order[5]).IsEqualTo("b.md 1:1 A");
    }

    [Test]
    public async Task Render_FiveThousandEntries_ShowsOnlyOnePage()
    {
        var entries = Enumerable.Range(0, 5000).Select(i => Entry($"f{i:D5}.md")).ToList();
        using var host = Host(entries);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(50);
        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 1 of 100");
        _ = await Assert.That(cut.Find("caption").TextContent).Contains("5000 entries");
    }

    [Test]
    public async Task Paging_NextAndPrevious_ChangePageAndDisableAtEnds()
    {
        var entries = Enumerable.Range(0, 120).Select(i => Entry($"f{i:D3}.md")).ToList();
        using var host = Host(entries);
        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("nav button")[0].HasAttribute("disabled")).IsTrue();
        await cut.FindAll("nav button")[1].ClickAsync();
        _ = await Assert.That(cut.FindAll("tbody tr")[0].QuerySelectorAll("td")[2].TextContent).IsEqualTo("f050.md");
        await cut.FindAll("nav button")[1].ClickAsync();
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(20);
        _ = await Assert.That(cut.FindAll("nav button")[1].HasAttribute("disabled")).IsTrue();
        await cut.FindAll("nav button")[0].ClickAsync();
        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 2 of 3");
    }

    [Test]
    public async Task Render_EntryOfStoredContentItem_LinksToEditor()
    {
        using var host = Host([Entry("blog/hello world.md")]);
        _ = await host.SeedAsync("hello world", "Title");

        var cut = host.Context.Render<DiagnosticsPage>();

        var link = cut.Find("tbody a");
        _ = await Assert
            .That(link.GetAttribute("href"))
            .IsEqualTo("http://localhost/content/blog/edit/blog/hello%20world.md");
        _ = await Assert.That(link.GetAttribute("aria-label")).IsEqualTo("Edit blog/hello world.md");
    }

    [Test]
    [Arguments("blog/missing.md")]
    [Arguments("blog/image.png")]
    [Arguments("")]
    [Arguments("../a.md")]
    [Arguments("a//b.md")]
    [Arguments("a\\b.md")]
    [Arguments("/etc/passwd")]
    public async Task Render_EntryWithoutEditableItem_HasNoLink(string path)
    {
        using var host = Host([Entry(path)]);
        _ = await host.SeedAsync("present", "Title");

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("a")).IsEmpty();
    }

    [Test]
    public async Task Render_ItemOfUnconfiguredCollection_HasNoLink()
    {
        using var host = Host([Entry("other/a.md")]);
        _ = await host.Store.SaveAsync(
            new NetEvolve.ForgeCMS.Abstractions.Content.ContentItem
            {
                Id = NetEvolve.ForgeCMS.Abstractions.Content.ContentId.New(),
                Collection = "gone",
                Path = new NetEvolve.ForgeCMS.Abstractions.Content.ContentPath("other/a.md"),
                Title = "T",
            },
            null,
            default
        );

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("a")).IsEmpty();
    }

    [Test]
    [Arguments("\"><script>alert(1)</script>.md")]
    [Arguments("javascript:alert(1)")]
    [Arguments("blog/<img src=x onerror=alert(1)>.md")]
    [Arguments("blog/a\u0001b\u202e.md")]
    [Arguments("../../etc/passwd")]
    public async Task Render_HostileTexts_AreEncodedAndInjectNothing(string hostile)
    {
        var cleaned = ContentDiagnosticText.Clean(hostile);
        using var host = Host([Entry(cleaned, "C<b>", 1, 1, "\"><script>alert(1)</script> " + cleaned)]);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("script")).IsEmpty();
        _ = await Assert.That(cut.FindAll("img")).IsEmpty();
        _ = await Assert.That(cut.FindAll("b")).IsEmpty();
        _ = await Assert.That(cut.FindAll("a")).IsEmpty();
        _ = await Assert.That(cut.Markup).DoesNotContain("<script");
        _ = await Assert.That(cut.FindAll("tbody td")[2].TextContent).IsEqualTo(cleaned);
        _ = await Assert.That(cut.FindAll("tbody td")[4].TextContent).Contains("<script>alert(1)</script>");
    }

    [Test]
    public async Task Render_HostileFileNameOfStoredItem_LinkIsEscapedAndStaysInAdmin()
    {
        const string name = "a\"><script>x</script>.md";
        using var host = Host([Entry("blog/" + name)]);
        _ = await host.Store.SaveAsync(
            new NetEvolve.ForgeCMS.Abstractions.Content.ContentItem
            {
                Id = NetEvolve.ForgeCMS.Abstractions.Content.ContentId.New(),
                Collection = "blog",
                Path = new NetEvolve.ForgeCMS.Abstractions.Content.ContentPath("blog/" + name),
                Title = "T",
            },
            null,
            default
        );

        var cut = host.Context.Render<DiagnosticsPage>();

        var href = cut.Find("tbody a").GetAttribute("href")!;
        _ = await Assert.That(href).StartsWith("http://localhost/content/blog/edit/blog/");
        _ = await Assert.That(href).DoesNotContain("<");
        _ = await Assert.That(href).DoesNotContain("\"");
        _ = await Assert.That(cut.FindAll("script")).IsEmpty();
    }

    [Test]
    public async Task Nav_LinksToDiagnostics()
    {
        using var host = new ContentTestHost();

        var cut = host.Context.Render<DiagnosticsNav>();

        _ = await Assert.That(cut.Find("a").GetAttribute("href")).IsEqualTo("http://localhost/diagnostics");
        _ = await Assert.That(cut.Find("a").TextContent).IsEqualTo("Diagnostics");
    }

    [Test]
    public async Task Render_ErrorSeverity_IsShownAsText()
    {
        using var host = Host([
            new ContentDiagnosticEntry(ContentDiagnosticSeverity.Error, "Code", "blog/a.md", null, null, "Synthetic"),
        ]);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.Find("tbody td").TextContent).IsEqualTo("Error");
    }
}
