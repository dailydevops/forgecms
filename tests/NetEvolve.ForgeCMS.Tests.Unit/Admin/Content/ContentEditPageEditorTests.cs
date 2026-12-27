namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The Razor side of the Markdown editor: the script mounts over the textarea, so the markup carries what the script reads.</summary>
public class ContentEditPageEditorTests
{
    private static readonly string[] CommandNames =
    [
        "bold",
        "italic",
        "heading",
        "link",
        "quote",
        "code",
        "bullet",
        "numbered",
    ];

    private sealed class Culture : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public Culture(string name) => CultureInfo.CurrentUICulture = new CultureInfo(name);

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static IRenderedComponent<ContentEditPage> Render(ContentTestHost host, string? path = null) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, path).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    [Test]
    public async Task Textarea_StaysInTheMarkup_AndIsStillBound()
    {
        using var host = new ContentTestHost();
        var cut = Render(host);

        await cut.Find("#body").InputAsync(new ChangeEventArgs { Value = "Typed" });

        _ = await Assert.That(cut.FindAll("textarea#body")).HasSingleItem();
        _ = await Assert.That(cut.Find("iframe").GetAttribute("srcdoc")).Contains("Typed");
    }

    [Test]
    public async Task Markup_HasHostForTheScript_ThatPointsAtTheTextarea()
    {
        using var host = new ContentTestHost();

        var cut = Render(host);

        var editor = cut.Find("[data-forge-editor]");
        _ = await Assert.That(editor.GetAttribute("data-forge-editor")).IsEqualTo("body");
        _ = await Assert.That(editor.QuerySelector("[data-editor-surface]")).IsNotNull();
    }

    [Test]
    public async Task Textarea_IsNamedByTheExistingLabel()
    {
        using var host = new ContentTestHost();

        var cut = Render(host);

        var label = cut.Find("label[for=body]");
        _ = await Assert.That(label.Id).IsEqualTo("body-label");
        _ = await Assert.That(label.TextContent).IsEqualTo("Markdown");
    }

    [Test]
    public async Task Language_OfTheItem_Wins()
    {
        using var host = new ContentTestHost();
        _ = await host.Store.SaveAsync(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "blog",
                Path = new ContentPath("blog/de.md"),
                Title = "Hallo",
                Body = "Text",
                Language = "de-AT",
                Metadata = new Dictionary<string, object?>(),
            },
            null,
            default
        );

        var cut = Render(host, "blog/de.md");

        _ = await Assert.That(cut.Find("#body").GetAttribute("lang")).IsEqualTo("de-AT");
        _ = await Assert.That(cut.Find("#body").GetAttribute("spellcheck")).IsEqualTo("true");
    }

    [Test]
    public async Task Language_WithoutItemLanguage_IsTheSiteDefault()
    {
        // The synthetic site has the default language "en"; the admin UI culture is different here.
        using var culture = new Culture("de");
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("plain", "Plain");

        var existing = Render(host, "blog/plain.md");
        var created = Render(host);

        _ = await Assert.That(existing.Find("#body").GetAttribute("lang")).IsEqualTo("en");
        _ = await Assert.That(created.Find("#body").GetAttribute("lang")).IsEqualTo("en");
        _ = await Assert.That(created.Find("#body").GetAttribute("spellcheck")).IsEqualTo("true");
    }

    [Test]
    public async Task ReadOnlyItem_DisablesTextareaAndToolbar()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, "author-1");
        _ = await host.SeedAsync("foreign", "other-2");

        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog")
                .Add(c => c.Path, "blog/foreign.md")
                .Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        _ = await Assert.That(cut.Find("#body").HasAttribute("disabled")).IsTrue();
        var buttons = cut.FindAll("[data-forge-editor] button");
        _ = await Assert.That(buttons.Count).IsEqualTo(CommandNames.Length);
        _ = await Assert.That(buttons.All(b => b.HasAttribute("disabled"))).IsTrue();
    }

    [Test]
    public async Task Toolbar_HasOneRealButtonPerCommand_WithEnglishLabels()
    {
        using var host = new ContentTestHost();

        var cut = Render(host);

        var toolbar = cut.Find("[data-forge-editor] [role=toolbar]");
        _ = await Assert.That(toolbar.GetAttribute("aria-label")).IsEqualTo("Formatting");
        var buttons = toolbar.QuerySelectorAll("button").ToArray();
        _ = await Assert
            .That(buttons.Select(b => b.GetAttribute("data-editor-command") ?? string.Empty))
            .IsEquivalentTo(CommandNames);
        _ = await Assert.That(buttons.All(b => b.GetAttribute("type") == "button")).IsTrue();
        _ = await Assert
            .That(buttons.Select(b => b.TextContent))
            .IsEquivalentTo(["Bold", "Italic", "Heading", "Link", "Quote", "Code", "Bulleted list", "Numbered list"]);
        _ = await Assert.That(buttons.Any(b => b.HasAttribute("disabled"))).IsFalse();
    }

    [Test]
    public async Task Toolbar_HasGermanLabels()
    {
        using var culture = new Culture("de");
        using var host = new ContentTestHost();

        var cut = Render(host);

        var toolbar = cut.Find("[data-forge-editor] [role=toolbar]");
        _ = await Assert.That(toolbar.GetAttribute("aria-label")).IsEqualTo("Formatierung");
        _ = await Assert
            .That(toolbar.QuerySelectorAll("button").Select(b => b.TextContent))
            .IsEquivalentTo(["Fett", "Kursiv", "Überschrift", "Link", "Zitat", "Code", "Aufzählung", "Nummerierung"]);
    }

    [Test]
    public async Task Markup_HasNoInlineScriptStyleOrHandler()
    {
        using var host = new ContentTestHost();

        var cut = Render(host);

        _ = await Assert.That(cut.FindAll("script, style")).IsEmpty();
        _ = await Assert.That(cut.FindAll("[data-forge-editor] [style]")).IsEmpty();
        _ = await Assert
            .That(
                cut.FindAll("[data-forge-editor] *")
                    .Any(e => e.Attributes.Any(a => a.Name.StartsWith("on", StringComparison.Ordinal)))
            )
            .IsFalse();
    }
}
