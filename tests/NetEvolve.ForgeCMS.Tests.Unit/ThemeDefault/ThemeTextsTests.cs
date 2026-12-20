namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Theme.Standard;

public partial class ThemeTextsTests
{
    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""\bT(?:exts)?(?:\["(?<k>\w+)"\]|\.Format\("(?<k>\w+)")""")]
    private static partial Regex Usage();

    private static Dictionary<string, string> Read(string file) =>
        XDocument
            .Load(Path.Combine(ThemeRender.ProjectDirectory, file))
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);

    [Test]
    public async Task German_HasTheSameKeysAsEnglish()
    {
        var en = Read("ThemeTexts.resx");
        var de = Read("ThemeTexts.de.resx");

        _ = await Assert.That(en.Keys.Except(de.Keys).Concat(de.Keys.Except(en.Keys))).IsEmpty();
    }

    [Test]
    public async Task BothLanguages_HaveNoEmptyValue()
    {
        var empty = Read("ThemeTexts.resx")
            .Concat(Read("ThemeTexts.de.resx"))
            .Where(p => string.IsNullOrWhiteSpace(p.Value))
            .Select(p => p.Key);

        _ = await Assert.That(empty).IsEmpty();
    }

    [Test]
    public async Task German_HasTheSamePlaceholdersAsEnglish()
    {
        var en = Read("ThemeTexts.resx");
        var de = Read("ThemeTexts.de.resx");
        var mismatches = en.Where(p => de.ContainsKey(p.Key) && !Indexes(p.Value).SequenceEqual(Indexes(de[p.Key])))
            .Select(p => p.Key);

        _ = await Assert.That(mismatches).IsEmpty();
    }

    [Test]
    public async Task EveryKey_IsUsedByAComponent_AndEveryUsedKeyExists()
    {
        var used = Directory
            .EnumerateFiles(ThemeRender.ProjectDirectory, "*.razor")
            .SelectMany(f => Usage().Matches(File.ReadAllText(f)).Select(m => m.Groups["k"].Value))
            .ToHashSet();
        var keys = Read("ThemeTexts.resx").Keys.ToHashSet();

        _ = await Assert.That(keys.Except(used)).IsEmpty();
        _ = await Assert.That(used.Except(keys)).IsEmpty();
    }

    [Test]
    [Arguments("de", "Zurück")]
    [Arguments("de-AT", "Zurück")]
    [Arguments("de-DE", "Zurück")]
    [Arguments("en", "Previous")]
    [Arguments("en-US", "Previous")]
    [Arguments("fr", "Previous")]
    [Arguments("xx-YY", "Previous")]
    [Arguments("not a tag!!", "Previous")]
    [Arguments("", "Previous")]
    [Arguments(null, "Previous")]
    public async Task Language_ResolvesToTheNearestShippedLanguage(string? tag, string expected) =>
        _ = await Assert.That(ThemeTexts.For(tag)["Previous"]).IsEqualTo(expected);

    [Test]
    public async Task AmbientCulture_IsIgnored()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");

            _ = await Assert.That(ThemeTexts.For("en")["Previous"]).IsEqualTo("Previous");
            _ = await Assert.That(ThemeTexts.English["Previous"]).IsEqualTo("Previous");
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Test]
    public async Task KeyMissingInALanguage_FallsBackToEnglish()
    {
        var texts = new ThemeTexts(new FakeResources(), CultureInfo.GetCultureInfo("de"), null);

        _ = await Assert.That(texts["OnlyEnglish"]).IsEqualTo("english text");
        _ = await Assert.That(texts["Both"]).IsEqualTo("deutscher Text");
    }

    [Test]
    public async Task KeyMissingEverywhere_ShowsTheKeyAndLogsOneWarning_WithoutThrowing()
    {
        var logger = new ListLogger();
        var texts = new ThemeTexts(new FakeResources(), CultureInfo.GetCultureInfo("de"), logger);

        var value = texts["Nope"];

        _ = await Assert.That(value).IsEqualTo("Nope");
        _ = await Assert.That(logger.Warnings).Count().IsEqualTo(1);
        _ = await Assert.That(logger.Warnings[0]).Contains("Nope");
    }

    [Test]
    public async Task Plural_UsesTwoKeys_AndNumbersAreInvariant()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de");
            var one = await Render(ThemeTexts.For("de").Format("SearchResultsOne", 1, "x"));
            var other = await Render(ThemeTexts.For("de").Format("SearchResultsOther", 1234, "x"));

            _ = await Assert.That(one).IsEqualTo("1 Ergebnis für „x“");
            _ = await Assert.That(other).IsEqualTo("1234 Ergebnisse für „x“");
            _ = await Assert
                .That(await Render(ThemeTexts.English.Format("SearchResultsOther", 1234, "x")))
                .IsEqualTo("1234 results for “x”");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public async Task Format_EncodesArguments()
    {
        var html = await Render(ThemeTexts.For("de").Format("SearchNoResults", "<script>alert(1)</script>"));

        _ = await Assert.That(html).DoesNotContain("<script>").And.Contains("&lt;script&gt;");
    }

    private static async Task<string> Render(RenderFragment fragment)
    {
        using var provider = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<Microsoft.AspNetCore.Components.CascadingValue<int>>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { ["Value"] = 0, ["ChildContent"] = fragment }
                    )
                )
            ).ToHtmlString()
        );
    }

    private static int[] Indexes(string value) =>
        [
            .. Placeholder()
                .Matches(value)
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Order(),
        ];

    private sealed class FakeResources : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture)
        {
            var german = culture?.TwoLetterISOLanguageName == "de";
            return name switch
            {
                "Both" => german ? "deutscher Text" : "english text",
                "OnlyEnglish" when !german => "english text",
                _ => null,
            };
        }
    }

    private sealed class ListLogger : ILogger
    {
        internal List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
