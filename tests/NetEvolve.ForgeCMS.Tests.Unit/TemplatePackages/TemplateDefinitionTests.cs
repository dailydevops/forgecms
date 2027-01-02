namespace NetEvolve.ForgeCMS.Tests.Unit.TemplatePackages;

using System.Text.Json;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

// File and parameter checks of the dotnet new templates. The pack-and-build test in the integration project covers the rest.
public partial class TemplateDefinitionTests
{
    private const string Placeholder = "0.0.0-forgecms";

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task Template_HasDefinition_WithShortNameAndSourceName(
        string shortName,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = Read(shortName);
        var root = document.RootElement;

        _ = await Assert.That(root.GetProperty("shortName").GetString()).IsEqualTo(shortName);
        _ = await Assert.That(root.GetProperty("identity").GetString()).StartsWith("NetEvolve.ForgeCMS.Templates.");
        _ = await Assert.That(root.GetProperty("sourceName").GetString()).IsNotNullOrWhiteSpace();
        _ = await Assert.That(root.GetProperty("tags").GetProperty("language").GetString()).IsEqualTo("C#");
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task ForgeCmsVersion_IsFixedTextParameter_ThatReplacesThePlaceholder(
        string shortName,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = Read(shortName);
        var symbol = document.RootElement.GetProperty("symbols").GetProperty("ForgeCmsVersion");

        _ = await Assert.That(symbol.GetProperty("type").GetString()).IsEqualTo("parameter");
        _ = await Assert.That(symbol.GetProperty("datatype").GetString()).IsEqualTo("text");
        var defaultValue = symbol.GetProperty("defaultValue").GetString();
        _ = await Assert.That(defaultValue).IsEqualTo(Placeholder);
        _ = await Assert.That(defaultValue).DoesNotContain("*");
        _ = await Assert.That(symbol.GetProperty("replaces").GetString()).IsEqualTo(Placeholder);
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task ProjectFile_IsStoredAsTemplate_AndEveryForgeCmsPackageUsesThePlaceholder(
        string shortName,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var folder = Path.Combine(TemplateRoot(), shortName);
        // A *.csproj below src/ would have to be part of the solution (SrcProjectsTests), so the file is renamed by the template.
        var projects = Directory.GetFiles(folder, "*.csproj", SearchOption.AllDirectories);
        _ = await Assert.That(projects).IsEmpty();

        var file = Directory.GetFiles(folder, "*.csproj.template", SearchOption.TopDirectoryOnly).Single();
        var text = await File.ReadAllTextAsync(file, cancellationToken);
        var references = PackageReference().Matches(text);
        _ = await Assert.That(references.Count).IsGreaterThan(0);
        foreach (var reference in references.Cast<Match>())
        {
            _ = await Assert.That(reference.Groups["version"].Value).IsEqualTo(Placeholder).Because(reference.Value);
        }

        using var document = Read(shortName);
        var rename = document
            .RootElement.GetProperty("sources")[0]
            .GetProperty("rename")
            .GetProperty(Path.GetFileName(file));
        _ = await Assert.That(rename.GetString()).EndsWith(".csproj");
    }

    [Test]
    public async Task Theme_RegistersEveryRequiredSlot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var source = await File.ReadAllTextAsync(
            Path.Combine(TemplateRoot(), "forgecms-theme", "SiteTheme.cs"),
            cancellationToken
        );
        var registered = UseCall()
            .Matches(source)
            .Select(m => m.Groups["slot"].Value)
            .ToHashSet(StringComparer.Ordinal);
        var required = new ForgeTemplateRegistry().MissingSlots().Select(t => t.Name).ToList();

        _ = await Assert.That(required.Count).IsGreaterThan(0);
        foreach (var slot in required)
        {
            _ = await Assert.That(registered).Contains(slot);
        }

        _ = await Assert.That(source).Contains(nameof(IForgeTheme));
    }

    // Optional slots the core fills only when the feature is used. Without SearchResults the search stays unavailable, so no
    // form shows.
    [Test]
    [Arguments(nameof(LanguageSwitcher))]
    [Arguments(nameof(SearchForm))]
    [Arguments(nameof(SearchResults))]
    [Arguments(nameof(AuthorBox))]
    [Arguments(nameof(AuthorPage))]
    [Arguments(nameof(AuthorOverview))]
    [Arguments(nameof(TermOverview))]
    [Arguments(nameof(PageToc))]
    [Arguments(nameof(ReadingTime))]
    [Arguments(nameof(RelatedPosts))]
    [Arguments(nameof(SeriesNavigation))]
    [Arguments(nameof(PostNavigation))]
    public async Task Theme_RegistersTheConfigurableFeatureSlots(string slot, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var source = await File.ReadAllTextAsync(
            Path.Combine(TemplateRoot(), "forgecms-theme", "SiteTheme.cs"),
            cancellationToken
        );

        _ = await Assert.That(UseCall().Matches(source).Select(m => m.Groups["slot"].Value).ToList()).Contains(slot);
    }

    // The generated theme cannot use the default theme's assets, so it ships a copy that must not drift.
    [Test]
    public async Task Theme_ShipsTheConsentScriptOfTheDefaultTheme(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var expected = await File.ReadAllTextAsync(
            Path.Combine(RepositoryRoot(), "src", "NetEvolve.ForgeCMS.Theme.Default", "wwwroot", "consent.js"),
            cancellationToken
        );
        var actual = await File.ReadAllTextAsync(
            Path.Combine(TemplateRoot(), "forgecms-theme", "wwwroot", "consent.js"),
            cancellationToken
        );

        _ = await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    public async Task Site_RegistersTheCoreFeaturesOfTheIssue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var program = await File.ReadAllTextAsync(
            Path.Combine(TemplateRoot(), "forgecms-site", "Program.cs"),
            cancellationToken
        );

        foreach (
            var call in new[]
            {
                "AddFlatFileStore(",
                "AddForgeCmsTheme<",
                "AddContentType<",
                "AddModelEnricher<",
                "AddSiteSettings<",
                "AddForm<",
            }
        )
        {
            _ = await Assert.That(program).Contains(call);
        }

        var posts = Directory.GetFiles(
            Path.Combine(TemplateRoot(), "forgecms-site", "content", "posts"),
            "*.md",
            SearchOption.AllDirectories
        );
        _ = await Assert.That(posts).IsNotEmpty();
    }

    [Test]
    public async Task TemplatesProject_ExcludesTemplateSourcesFromCompilation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var project = await File.ReadAllTextAsync(
            Path.Combine(
                RepositoryRoot(),
                "src",
                "NetEvolve.ForgeCMS.Templates",
                "NetEvolve.ForgeCMS.Templates.csproj"
            ),
            cancellationToken
        );

        _ = await Assert.That(project).Contains("<PackageType>Template</PackageType>");
        _ = await Assert.That(project).Contains("<EnableDefaultItems>false</EnableDefaultItems>");
        _ = await Assert.That(project).Contains("<IncludeBuildOutput>false</IncludeBuildOutput>");
    }

    private static JsonDocument Read(string shortName) =>
        JsonDocument.Parse(
            File.ReadAllText(Path.Combine(TemplateRoot(), shortName, ".template.config", "template.json"))
        );

    private static string TemplateRoot() =>
        Path.Combine(RepositoryRoot(), "src", "NetEvolve.ForgeCMS.Templates", "content");

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ForgeCMS.slnx not found above the test output.");
    }

    [GeneratedRegex("""<PackageReference\s+Include="[^"]+"\s+Version="(?<version>[^"]*)"\s*/>""")]
    private static partial Regex PackageReference();

    [GeneratedRegex(@"\.Use<(?<slot>\w+)\s*,")]
    private static partial Regex UseCall();
}
