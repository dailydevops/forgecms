namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Plugins;

using System.Globalization;
using System.Resources;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

public class ForgeTextsTests
{
    [Test]
    [Arguments("de", "deutsch")]
    [Arguments("de-AT", "deutsch")]
    [Arguments("de-DE", "deutsch")]
    [Arguments("en", "english")]
    [Arguments("en-US", "english")]
    [Arguments("fr", "english")]
    [Arguments("xx-YY", "english")]
    [Arguments("not a tag!!", "english")]
    [Arguments("", "english")]
    [Arguments(null, "english")]
    public async Task Language_ResolvesToTheNearestShippedLanguage(string? tag, string expected) =>
        _ = await Assert.That(ForgeTexts.For(new FakeResources(), tag)["Both"]).IsEqualTo(expected);

    [Test]
    public async Task AmbientCulture_IsIgnored()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");

            _ = await Assert.That(ForgeTexts.For(new FakeResources(), "en")["Both"]).IsEqualTo("english");
            _ = await Assert.That(ForgeTexts.English(new FakeResources())["Both"]).IsEqualTo("english");
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Test]
    public async Task KeyMissingInALanguage_FallsBackToEnglish()
    {
        var texts = new ForgeTexts(new FakeResources(), CultureInfo.GetCultureInfo("de"), null);

        _ = await Assert.That(texts["OnlyEnglish"]).IsEqualTo("english only");
        _ = await Assert.That(texts["Both"]).IsEqualTo("deutsch");
    }

    [Test]
    public async Task KeyMissingEverywhere_ShowsTheKeyAndLogsOneWarning_WithoutThrowing()
    {
        var logger = new ListLogger();
        var texts = new ForgeTexts(new FakeResources(), CultureInfo.GetCultureInfo("de"), logger);

        var value = texts["Nope"];

        _ = await Assert.That(value).IsEqualTo("Nope");
        _ = await Assert.That(logger.Warnings).Count().IsEqualTo(1);
        _ = await Assert.That(logger.Warnings[0]).Contains("Nope");
    }

    [Test]
    public async Task Format_EncodesArguments_AndWritesNumbersInvariant()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de");
            var texts = ForgeTexts.For(new FakeResources(), "de");

            var html = await Render(texts.Format("Args", 1234.5, "<script>alert(1)</script>"));

            _ = await Assert.That(html).DoesNotContain("<script>").And.Contains("&lt;script&gt;");
            _ = await Assert.That(html).StartsWith("1234.5 ");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public async Task Format_RendersAFragmentArgumentAsGiven()
    {
        var texts = ForgeTexts.For(new FakeResources(), "en");

        var html = await Render(texts.Format("Args", 1, (RenderFragment)(b => b.AddMarkupContent(0, "<b>x</b>"))));

        _ = await Assert.That(html).Contains("<b>x</b>");
    }

    private static async Task<string> Render(RenderFragment fragment)
    {
        using var provider = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<CascadingValue<int>>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { ["Value"] = 0, ["ChildContent"] = fragment }
                    )
                )
            ).ToHtmlString()
        );
    }

    private sealed class FakeResources : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture)
        {
            var german = culture?.TwoLetterISOLanguageName == "de";
            return name switch
            {
                "Both" => german ? "deutsch" : "english",
                "OnlyEnglish" when !german => "english only",
                "Args" => "{0} {1}",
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
