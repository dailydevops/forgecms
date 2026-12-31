namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Diagnostics;

using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

public partial class DiagnosticTextsTests
{
    [GeneratedRegex(@"\{([A-Za-z]\w*)\}")]
    private static partial Regex Named();

    private sealed class FakeDiagnostics(IReadOnlyList<ContentDiagnosticEntry> entries) : IContentDiagnostics
    {
        public int DroppedCount => 0;

        public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null) => entries;
    }

    private sealed class Culture : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public Culture(string name) => CultureInfo.CurrentUICulture = new CultureInfo(name);

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static string DiagnosticsDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(
            dir?.FullName ?? throw new InvalidOperationException("Repository root not found."),
            "src",
            "NetEvolve.ForgeCMS.Admin",
            "Diagnostics"
        );
    }

    private static Dictionary<string, string> Resources(string file) =>
        XDocument
            .Load(Path.Combine(DiagnosticsDirectory(), file))
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);

    private static string[] Codes() =>
        [
            .. typeof(ContentDiagnosticCodes)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral)
                .Select(f => (string)f.GetRawConstantValue()!),
        ];

    private static string[] Placeholders(string text) =>
        [.. Named().Matches(text).Select(m => m.Groups[1].Value).Distinct().Order()];

    private static IStringLocalizer Localizer()
    {
        var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        return services.GetRequiredService<IStringLocalizer<DiagnosticsResources>>();
    }

    private static ContentDiagnosticEntry Entry(string code, params (string Name, string Value)[] arguments) =>
        new(ContentDiagnosticSeverity.Warning, code, "docs/a.md", null, null, "The English message.")
        {
            Arguments = ContentDiagnosticArguments.Of(arguments),
        };

    [Test]
    public async Task EveryCode_HasARowInTheDocumentation()
    {
        var documented = DiagnosticsDocTable.Rows().Select(r => r.Code).Distinct().ToArray();

        _ = await Assert.That(Codes().Except(documented)).IsEmpty();
        _ = await Assert.That(documented.Except(Codes())).IsEmpty();
    }

    [Test]
    public async Task TheTableInTheCode_IsTheTableInTheDocumentation()
    {
        var documented = DiagnosticsDocTable
            .Rows()
            .Select(r => $"{r.Code}|{r.Kind}|{string.Join(',', r.Arguments)}")
            .Order()
            .ToArray();
        var code = DiagnosticTexts
            .Rows.Select(r => $"{r.Code}|{r.Kind}|{string.Join(',', r.Arguments)}")
            .Order()
            .ToArray();

        _ = await Assert.That(code).IsEquivalentTo(documented);
        _ = await Assert.That(DiagnosticTexts.Reasons.Order()).IsEquivalentTo(DiagnosticsDocTable.Reasons().Order());
    }

    [Test]
    public async Task EveryRow_HasAnEnglishAndAGermanText_WithTheDocumentedPlaceholders()
    {
        var en = Resources("DiagnosticsResources.resx");
        var de = Resources("DiagnosticsResources.de.resx");
        var problems = new List<string>();
        foreach (var row in DiagnosticTexts.Rows)
        {
            var expected = row.Arguments.Order().ToArray();
            foreach (var (language, texts) in new[] { ("en", en), ("de", de) })
            {
                if (!texts.TryGetValue(row.Key, out var text) || string.IsNullOrWhiteSpace(text))
                {
                    problems.Add($"{language}: {row.Key} missing");
                }
                else if (!Placeholders(text).All(expected.Contains))
                {
                    problems.Add($"{language}: {row.Key} has a placeholder that is not documented");
                }
                else if (Placeholders(text).Length == 0)
                {
                    problems.Add($"{language}: {row.Key} shows none of the values");
                }
            }

            // Both languages show the same values.
            if (
                en.TryGetValue(row.Key, out var e)
                && de.TryGetValue(row.Key, out var d)
                && !Placeholders(e).SequenceEqual(Placeholders(d))
            )
            {
                problems.Add($"{row.Key}: placeholders of en and de differ");
            }
        }

        foreach (var reason in DiagnosticTexts.Reasons)
        {
            foreach (var (language, texts) in new[] { ("en", en), ("de", de) })
            {
                if (!texts.TryGetValue($"Reason.{reason}", out var text) || string.IsNullOrWhiteSpace(text))
                {
                    problems.Add($"{language}: Reason.{reason} missing");
                }
            }
        }

        _ = await Assert.That(problems).IsEmpty();
    }

    [Test]
    public async Task EveryRow_ShowsItsValues_InBothLanguages_AndLeavesNoPlaceholder()
    {
        var localizer = Localizer();
        foreach (var language in new[] { "en", "de" })
        {
            using var culture = new Culture(language);
            foreach (var row in DiagnosticTexts.Rows)
            {
                var arguments = row.Arguments.Select(a => (a, a == "reason" ? "dotSegment" : $"<{a}>")).ToList();
                if (row.Kind is not null)
                {
                    arguments.Add(("kind", row.Kind));
                }

                var text = DiagnosticTexts.Of(localizer, Entry(row.Code, [.. arguments]));

                _ = await Assert.That(text).IsNotEqualTo("The English message.");
                foreach (var argument in row.Arguments.Where(a => a != "reason"))
                {
                    _ = await Assert.That(text).Contains($"<{argument}>");
                }

                _ = await Assert.That(Named().IsMatch(text)).IsFalse();
            }
        }
    }

    [Test]
    public async Task German_IsDifferentFromEnglish_ForEveryRow()
    {
        var localizer = Localizer();
        var texts = new Dictionary<string, string>();
        foreach (var language in new[] { "en", "de" })
        {
            using var culture = new Culture(language);
            foreach (var row in DiagnosticTexts.Rows)
            {
                var arguments = row.Arguments.Select(a => (a, a == "reason" ? "dotSegment" : "v")).ToList();
                if (row.Kind is not null)
                {
                    arguments.Add(("kind", row.Kind));
                }

                texts[$"{language}:{row.Key}"] = DiagnosticTexts.Of(localizer, Entry(row.Code, [.. arguments]));
            }
        }

        var same = DiagnosticTexts.Rows.Where(r => texts[$"en:{r.Key}"] == texts[$"de:{r.Key}"]).Select(r => r.Key);
        _ = await Assert.That(same).IsEmpty();
    }

    [Test]
    [Arguments("en", "docs/a.md", "The document at '/x.xml' of the plugin 'geo' is hidden by the file 'docs/a.md'")]
    [Arguments("de", "docs/a.md", "Das Dokument unter „/x.xml“ des Plugins „geo“ wird von der Datei „docs/a.md“")]
    public async Task DocumentShadowed_WithAPlugin_ShowsThePluginName(
        string language,
        string file,
        string expectedStart
    )
    {
        using var culture = new Culture(language);

        var text = DiagnosticTexts.Of(
            Localizer(),
            Entry(
                ContentDiagnosticCodes.DocumentShadowed,
                ("kind", "file"),
                ("address", "/x.xml"),
                ("plugin", "geo"),
                ("file", file)
            )
        );

        _ = await Assert.That(text).StartsWith(expectedStart);
    }

    [Test]
    public async Task DocumentShadowed_WithoutAPlugin_KeepsTheTextWithoutAPluginName()
    {
        using var culture = new Culture("en");

        var text = DiagnosticTexts.Of(
            Localizer(),
            Entry(ContentDiagnosticCodes.DocumentShadowed, ("kind", "term"), ("address", "/x.xml"))
        );

        _ = await Assert.That(text).DoesNotContain("plugin");
    }

    [Test]
    public async Task German_KnownEntry_IsBuiltFromCodeAndArguments()
    {
        using var culture = new Culture("de");

        var text = DiagnosticTexts.Of(
            Localizer(),
            Entry(
                ContentDiagnosticCodes.InvalidPermalink,
                ("kind", "ignored"),
                ("file", "docs/a.md"),
                ("value", "'/x y'"),
                ("reason", "forbiddenCharacter")
            )
        );

        _ = await Assert.That(text).StartsWith("Der Permalink '/x y' von „docs/a.md“ wird ignoriert: er enthält");
    }

    [Test]
    public async Task English_KnownEntry_IsBuiltFromCodeAndArguments()
    {
        using var culture = new Culture("en");

        var text = DiagnosticTexts.Of(
            Localizer(),
            Entry(ContentDiagnosticCodes.AliasCollision, ("kind", "existing"), ("alias", "/old"), ("file", "docs/a.md"))
        );

        _ = await Assert
            .That(text)
            .IsEqualTo("Alias '/old' of 'docs/a.md' is dropped: it equals an existing address, which keeps working.");
    }

    [Test]
    [Arguments("UnknownCode", "kind", "x")]
    [Arguments("InvalidOwner", "none", "")]
    public async Task UnknownCode_OrMissingValue_FallsBackToTheEnglishMessage(string code, string name, string value)
    {
        using var culture = new Culture("de");
        var entry = code == "InvalidOwner" ? Entry(code) : Entry(code, (name, value));

        _ = await Assert.That(DiagnosticTexts.Of(Localizer(), entry)).IsEqualTo("The English message.");
    }

    [Test]
    public async Task UnknownKind_UnknownReason_AndNoArguments_FallBackToTheEnglishMessage()
    {
        using var culture = new Culture("de");
        var localizer = Localizer();

        var unknownKind = Entry(ContentDiagnosticCodes.InvalidAlias, ("kind", "future"), ("file", "a"));
        var unknownReason = Entry(
            ContentDiagnosticCodes.InvalidPermalink,
            ("kind", "draft"),
            ("reason", "{file}"),
            ("file", "a")
        );
        var none = Entry(ContentDiagnosticCodes.InvalidPermalink);
        var missingKindOfAKindRow = Entry(ContentDiagnosticCodes.InvalidAlias, ("file", "a"), ("limit", "32"));

        _ = await Assert.That(DiagnosticTexts.Of(localizer, unknownKind)).IsEqualTo("The English message.");
        _ = await Assert.That(DiagnosticTexts.Of(localizer, unknownReason)).IsEqualTo("The English message.");
        _ = await Assert.That(DiagnosticTexts.Of(localizer, none)).IsEqualTo("The English message.");
        _ = await Assert.That(DiagnosticTexts.Of(localizer, missingKindOfAKindRow)).IsEqualTo("The English message.");
    }

    [Test]
    public async Task ARowWithoutAResource_FallsBackToTheEnglishMessage()
    {
        // A kind-less lookup of a code whose rows all have a kind and a missing resource both end in the message.
        var localizer = new EmptyLocalizer();

        var text = DiagnosticTexts.Of(localizer, Entry(ContentDiagnosticCodes.InvalidOwner, ("file", "a.md")));

        _ = await Assert.That(text).IsEqualTo("The English message.");
    }

    private sealed class EmptyLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static readonly string[] Hostile =
    [
        "<script>alert(1)</script>",
        "<img src=x onerror=alert(1)>",
        "{file}",
        "{0} {1}",
        "a\u202Eb",
        "\u0007bell",
        "&amp; \"quote\" 'single'",
        "{reason}",
    ];

    [Test]
    [Arguments("en")]
    [Arguments("de")]
    public async Task HostileValues_AreShownEncoded_AndNeverInterpreted(string language)
    {
        using var culture = new Culture(language);
        var entries = Hostile
            .Select(h =>
                Entry(
                    ContentDiagnosticCodes.InvalidAlias,
                    ("kind", "value"),
                    ("file", h),
                    ("value", h),
                    ("reason", "dotSegment")
                )
            )
            .Append(
                Entry(ContentDiagnosticCodes.Unreadable, ("file", "x.md"), ("detail", new string('A', 5000) + "<b>"))
            )
            .ToList();
        using var host = new ContentTestHost();
        _ = host.Context.Services.AddSingleton<IContentDiagnostics>(new FakeDiagnostics(entries));

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("script")).IsEmpty();
        _ = await Assert.That(cut.FindAll("img")).IsEmpty();
        _ = await Assert.That(cut.FindAll("b")).IsEmpty();
        var cells = cut.FindAll("tbody tr").Select(r => r.QuerySelectorAll("td")[4].TextContent).ToList();
        _ = await Assert.That(cells.Count).IsEqualTo(entries.Count);
        // The text of the markup and of the braces is visible as text, once, and not expanded a second time.
        _ = await Assert
            .That(cells.Any(c => c.Contains("<script>alert(1)</script>", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert.That(cells.Any(c => c.Contains("{0} {1}", StringComparison.Ordinal))).IsTrue();
        _ = await Assert
            .That(
                cells.Any(c =>
                    c.Contains("{file}", StringComparison.Ordinal) && !c.Contains("{reason}", StringComparison.Ordinal)
                )
            )
            .IsTrue();
        _ = await Assert.That(cells.Any(c => c.Contains("a?b", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(cells.Any(c => c.IndexOfAny(['\u202E', '\u0007']) >= 0)).IsFalse();
        _ = await Assert.That(cells.Max(c => c.Length)).IsLessThan(500);
        _ = await Assert.That(cut.Markup.Contains("&lt;script&gt;", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    [Arguments("en")]
    [Arguments("de")]
    public async Task TheDraftDialogEntries_UseTheSameHelper(string language)
    {
        using var culture = new Culture(language);
        using var host = new ContentTestHost();
        var entries = new List<ContentDiagnosticEntry>
        {
            Entry(ContentDiagnosticCodes.InvalidPermalink, ("kind", "draft"), ("reason", "reserved")),
            Entry("Foreign"),
        };

        var cut = host.Context.Render<DraftCheckEntries>(p => p.Add(c => c.Entries, entries));

        var items = cut.FindAll("li").Select(l => l.TextContent).ToList();
        _ = await Assert.That(items[1]).Contains("The English message.");
        _ = await Assert
            .That(items[0])
            .Contains(
                language == "de"
                    ? "Der Permalink ist ungültig: er liegt unter einem reservierten Präfix."
                    : "The permalink is invalid: it lies below a reserved prefix."
            );
    }
}
