namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Diagnostics;

using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Admin.Diagnostics;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

public partial class PluginDiagnosticTextsTests
{
    [GeneratedRegex(@"\{([A-Za-z]\w*)\}")]
    private static partial Regex Named();

    private sealed class Texts(Dictionary<string, string> values, bool throws = false) : IStringLocalizer
    {
        public LocalizedString this[string name] =>
            throws ? throw new InvalidOperationException("boom")
            : values.TryGetValue(name, out var v) ? new(name, v)
            : new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class Factory(IStringLocalizer localizer) : IStringLocalizerFactory
    {
        public IStringLocalizer Create(Type resourceSource) => localizer;

        public IStringLocalizer Create(string baseName, string location) => localizer;
    }

    private sealed class Culture : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public Culture(string name) => CultureInfo.CurrentUICulture = new CultureInfo(name);

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static ForgePluginRegistration Registration(string name, params ForgePluginDiagnosticCode[] codes)
    {
        var registration = new ForgePluginRegistration(typeof(PluginDiagnosticTextsTests), name);
        _ = new ForgePluginBuilder(registration).AddDiagnosticTexts<PluginDiagnosticTextsTests>(codes);
        return registration;
    }

    private static PluginDiagnosticTexts Plugins(
        IStringLocalizer localizer,
        params ForgePluginDiagnosticCode[] codes
    ) => new([Registration("texty", codes)], new Factory(localizer));

    private static ContentDiagnosticEntry Entry(string code, params (string Name, string Value)[] arguments) =>
        new(ContentDiagnosticSeverity.Warning, code, string.Empty, null, null, "The English message.")
        {
            Arguments = ContentDiagnosticArguments.Of(arguments),
        };

    private static IStringLocalizer CoreLocalizer() =>
        new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .BuildServiceProvider()
            .GetRequiredService<IStringLocalizer<DiagnosticsResources>>();

    private static string Show(PluginDiagnosticTexts plugins, ContentDiagnosticEntry entry) =>
        DiagnosticTexts.Of(CoreLocalizer(), entry, plugins);

    [Test]
    public async Task APluginCode_ShowsThePluginText_WithTheDeclaredArguments()
    {
        var plugins = Plugins(
            new Texts(new() { ["Diag.TextyFailed"] = "Failed for {name} ({count})." }),
            new ForgePluginDiagnosticCode("TextyFailed", "name", "count")
        );

        var text = Show(plugins, Entry("TextyFailed", ("name", "abc"), ("count", "3")));

        _ = await Assert.That(text).IsEqualTo("Failed for abc (3).");
    }

    [Test]
    public async Task AValueIsNeverScannedAgain_AndReasonIsNotMapped()
    {
        var plugins = Plugins(
            new Texts(new() { ["Diag.TextyFailed"] = "{name} / {reason}" }),
            new ForgePluginDiagnosticCode("TextyFailed", "name", "reason")
        );

        var text = Show(plugins, Entry("TextyFailed", ("name", "{reason}"), ("reason", "reserved")));

        _ = await Assert.That(text).IsEqualTo("{reason} / reserved");
    }

    [Test]
    public async Task ACoreCode_AlwaysShowsTheCoreText_EvenWhenAPluginHasTheKey()
    {
        // The registration rules stop a plugin from declaring a core code; this builds the registration around them
        // to prove that the resolution does not depend on that check alone.
        var registration = new ForgePluginRegistration(typeof(PluginDiagnosticTextsTests), "invalid");
        registration.DiagnosticTextList.Add(
            new ForgePluginDiagnosticTexts(
                typeof(PluginDiagnosticTextsTests),
                [new ForgePluginDiagnosticCode(ContentDiagnosticCodes.InvalidFrontMatter, "file", "detail")]
            )
        );
        var plugins = new PluginDiagnosticTexts(
            [registration],
            new Factory(new Texts(new() { [$"Diag.{ContentDiagnosticCodes.InvalidFrontMatter}"] = "HIJACKED" }))
        );

        using var culture = new Culture("en");
        var text = Show(plugins, Entry(ContentDiagnosticCodes.InvalidFrontMatter, ("file", "a.md"), ("detail", "x")));

        _ = await Assert.That(text).DoesNotContain("HIJACKED").And.Contains("a.md");
    }

    [Test]
    public async Task ACoreCode_WithoutAUsableCoreText_FallsBackToTheMessage_NotToAPluginText()
    {
        var registration = new ForgePluginRegistration(typeof(PluginDiagnosticTextsTests), "invalid");
        registration.DiagnosticTextList.Add(
            new ForgePluginDiagnosticTexts(
                typeof(PluginDiagnosticTextsTests),
                [new ForgePluginDiagnosticCode(ContentDiagnosticCodes.InvalidFrontMatter, "file")]
            )
        );
        var plugins = new PluginDiagnosticTexts(
            [registration],
            new Factory(new Texts(new() { [$"Diag.{ContentDiagnosticCodes.InvalidFrontMatter}"] = "HIJACKED" }))
        );

        // The core row needs "detail"; it is missing, so the message shows.
        var text = Show(plugins, Entry(ContentDiagnosticCodes.InvalidFrontMatter, ("file", "a.md")));

        _ = await Assert.That(text).IsEqualTo("The English message.");
    }

    [Test]
    public async Task AnUnknownCode_ShowsTheMessage()
    {
        var plugins = Plugins(new Texts([]), new ForgePluginDiagnosticCode("TextyFailed"));

        _ = await Assert.That(Show(plugins, Entry("Foreign"))).IsEqualTo("The English message.");
        _ = await Assert.That(Show(plugins, Entry("TextyFailed"))).IsEqualTo("The English message.");
    }

    [Test]
    public async Task APlaceholderThatIsNotDeclared_OrWithoutAValue_ShowsTheMessage()
    {
        var plugins = Plugins(
            new Texts(new() { ["Diag.TextyUndeclared"] = "{secret}", ["Diag.TextyMissing"] = "{name}" }),
            new ForgePluginDiagnosticCode("TextyUndeclared", "name"),
            new ForgePluginDiagnosticCode("TextyMissing", "name")
        );

        _ = await Assert
            .That(Show(plugins, Entry("TextyUndeclared", ("name", "a"), ("secret", "b"))))
            .IsEqualTo("The English message.");
        _ = await Assert.That(Show(plugins, Entry("TextyMissing"))).IsEqualTo("The English message.");
    }

    [Test]
    public async Task ALocalizerThatThrows_ShowsTheMessage()
    {
        var plugins = Plugins(new Texts([], throws: true), new ForgePluginDiagnosticCode("TextyFailed"));

        _ = await Assert.That(Show(plugins, Entry("TextyFailed"))).IsEqualTo("The English message.");
    }

    [Test]
    public async Task AFactoryThatThrows_ShowsTheMessage()
    {
        var plugins = new PluginDiagnosticTexts(
            [Registration("texty", new ForgePluginDiagnosticCode("TextyFailed"))],
            new ThrowingFactory()
        );

        _ = await Assert.That(Show(plugins, Entry("TextyFailed"))).IsEqualTo("The English message.");
    }

    private sealed class ThrowingFactory : IStringLocalizerFactory
    {
        public IStringLocalizer Create(Type resourceSource) => throw new InvalidOperationException("boom");

        public IStringLocalizer Create(string baseName, string location) => throw new InvalidOperationException("boom");
    }

    [Test]
    public async Task ThePluginText_IsCleaned()
    {
        var plugins = Plugins(
            new Texts(new() { ["Diag.TextyFailed"] = "a\u202Eb\u0007 {name}" }),
            new ForgePluginDiagnosticCode("TextyFailed", "name")
        );

        var text = Show(plugins, Entry("TextyFailed", ("name", "x")));

        _ = await Assert.That(text).IsEqualTo("a?b? x");
    }

    [Test]
    public async Task APluginTextWithMarkup_IsRenderedEncoded()
    {
        var plugins = Plugins(
            new Texts(new() { ["Diag.TextyFailed"] = "<b>x</b> {name}" }),
            new ForgePluginDiagnosticCode("TextyFailed", "name")
        );
        using var host = new ContentTestHost();
        _ = host.Context.Services.AddSingleton(plugins);
        var entries = new List<ContentDiagnosticEntry> { Entry("TextyFailed", ("name", "<i>y</i>")) };

        var cut = host.Context.Render<DraftCheckEntries>(p => p.Add(c => c.Entries, entries));

        _ = await Assert.That(cut.Markup).Contains("&lt;b&gt;x&lt;/b&gt; &lt;i&gt;y&lt;/i&gt;");
        _ = await Assert.That(cut.FindAll("b").Count).IsEqualTo(0);
    }

    [Test]
    [Arguments(
        "de",
        "Das Repository „example-org/example-repo“ steht nicht auf der Erlaubnisliste des Hosts; nur sein Name wird angezeigt."
    )]
    [Arguments(
        "en",
        "The repository 'example-org/example-repo' is not on the allow-list of the host; only its name is shown."
    )]
    [Arguments(
        "fr",
        "The repository 'example-org/example-repo' is not on the allow-list of the host; only its name is shown."
    )]
    public async Task ThePluginResources_ShowTheTextInTheLanguageOfTheAdmin(string language, string expected)
    {
        var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var plugin = new ForgePluginRegistration(typeof(GitHubPlugin), "github");
        new GitHubPlugin().Configure(new ForgePluginBuilder(plugin));
        var plugins = new PluginDiagnosticTexts([plugin], services.GetRequiredService<IStringLocalizerFactory>());

        using var culture = new Culture(language);
        var text = Show(plugins, Entry("GitHubRepositoryNotAllowed", ("name", "example-org/example-repo")));

        _ = await Assert.That(text).IsEqualTo(expected);
    }

    // Completeness of the first-party plugins: an English and a German text with the same placeholders, and a row in the documentation.
    public static IEnumerable<(Type Plugin, Type Resources, string Directory)> FirstParty()
    {
        yield return (typeof(GitHubPlugin), typeof(GitHubDiagnosticResources), "NetEvolve.ForgeCMS.Plugins.GitHub");
        yield return (typeof(NuGetPlugin), typeof(NuGetDiagnosticResources), "NetEvolve.ForgeCMS.Plugins.NuGet");
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static Dictionary<string, string> Resx(string project, string file) =>
        XDocument
            .Load(Path.Combine(RepositoryRoot(), "src", project, file))
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);

    [Test]
    [MethodDataSource(nameof(FirstParty))]
    public async Task EveryDeclaredCode_HasAnEnglishAndAGermanText_WithTheSamePlaceholders_AndADocumentationRow(
        Type pluginType,
        Type resources,
        string project
    )
    {
        ArgumentNullException.ThrowIfNull(resources);
        var plugin = (IForgePlugin)Activator.CreateInstance(pluginType)!;
        var registration = new ForgePluginRegistration(pluginType, plugin.Name);
        plugin.Configure(new ForgePluginBuilder(registration));
        var declared = registration.DiagnosticTexts.Single(t => t.Resources == resources).Codes;
        var en = Resx(project, resources.Name + ".resx");
        var de = Resx(project, resources.Name + ".de.resx");
        var documented = DocumentedPluginCodes();
        var problems = new List<string>();

        foreach (var code in declared)
        {
            var key = $"Diag.{code.Code}";
            if (!documented.TryGetValue(code.Code, out var arguments))
            {
                problems.Add($"{code.Code}: no row in docs/diagnostics.md");
            }
            else if (!arguments.Order().SequenceEqual(code.Arguments.Order()))
            {
                problems.Add($"{code.Code}: the documented arguments differ");
            }

            foreach (var (language, texts) in new[] { ("en", en), ("de", de) })
            {
                if (!texts.TryGetValue(key, out var text) || string.IsNullOrWhiteSpace(text))
                {
                    problems.Add($"{language}: {key} missing");
                    continue;
                }

                var placeholders = Named().Matches(text).Select(m => m.Groups[1].Value).Distinct().Order().ToArray();
                if (!placeholders.All(code.Arguments.Contains))
                {
                    problems.Add($"{language}: {key} has an undeclared placeholder");
                }

                if (placeholders.Length == 0)
                {
                    problems.Add($"{language}: {key} shows none of the values");
                }
            }

            if (
                en.TryGetValue(key, out var e)
                && de.TryGetValue(key, out var d)
                && !Named()
                    .Matches(e)
                    .Select(m => m.Value)
                    .Order()
                    .SequenceEqual(Named().Matches(d).Select(m => m.Value).Order())
            )
            {
                problems.Add($"{key}: the placeholders of English and German differ");
            }
        }

        _ = await Assert.That(en.Keys.Except(declared.Select(c => $"Diag.{c.Code}"))).IsEmpty();
        _ = await Assert.That(de.Keys.Except(declared.Select(c => $"Diag.{c.Code}"))).IsEmpty();
        _ = await Assert.That(problems).IsEmpty();
    }

    private static Dictionary<string, string[]> DocumentedPluginCodes()
    {
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot(), "docs", "diagnostics.md"));
        var start = Array.FindIndex(lines, l => l.StartsWith("## Codes of plugins", StringComparison.Ordinal));
        return lines
            .Skip(start + 1)
            .TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))
            .Where(l => l.StartsWith("| `", StringComparison.Ordinal))
            .Select(l => l.Trim('|').Split('|').Select(c => c.Trim()).ToArray())
            .ToDictionary(
                c => c[0].Trim('`'),
                c => c[3].Split(',').Select(a => a.Trim().Trim('`')).Where(a => a.Length > 0).ToArray()
            );
    }

    [Test]
    public async Task TheRealPluginResources_AreEmbeddedWithAGermanSatellite()
    {
        foreach (var (_, resources, _) in FirstParty())
        {
            _ = await Assert
                .That(resources.Assembly.GetManifestResourceNames())
                .Contains($"{resources.FullName}.resources");
            var german = resources.Assembly.GetSatelliteAssembly(new CultureInfo("de"));
            _ = await Assert.That(german).IsNotNull();
        }
    }
}
