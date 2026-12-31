namespace NetEvolve.ForgeCMS.Tests.Unit.Pictures;

using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Pictures;
using NetEvolve.ForgeCMS.Variants;

public class PlacementPictureTests
{
    private sealed class FakePlacements(params Placement[] all) : IPlacementCatalog
    {
        public IReadOnlyList<Placement> All => all;

        public bool TryGet(string name, [NotNullWhen(true)] out Placement? placement)
        {
            placement = all.FirstOrDefault(p => p.Name == name);
            return placement is not null;
        }
    }

    private sealed class FakeVariants(params AssetInfo[] variants) : IVariantCatalog
    {
        public ValueTask<IReadOnlyList<AssetInfo>> ListAsync(AssetPath original, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<AssetInfo>>(variants);
    }

    private sealed class Warnings : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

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
                Messages.Add(formatter(state, exception));
            }
        }

        public void Dispose() { }
    }

    private static async Task<(string Html, Warnings Log)> RenderAsync(
        Dictionary<string, object?> parameters,
        params AssetInfo[] variants
    )
    {
        var log = new Warnings();
        using var provider = new ServiceCollection()
            .AddLogging(b => b.AddProvider(log))
            .AddSingleton<IPlacementCatalog>(new FakePlacements(new Placement("hero", new AspectRatio(2, 1), [320])))
            .AddScoped<IVariantCatalog>(_ => new FakeVariants(variants))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<PlacementPicture>(ParameterView.FromDictionary(parameters))
            ).ToHtmlString()
        );
        return (html, log);
    }

    private static Dictionary<string, object?> Parameters(string placement) =>
        new()
        {
            ["AssetPath"] = new AssetPath("media/photo.jpg"),
            ["Placement"] = placement,
            ["Alt"] = "A cat",
        };

    [Test]
    public async Task Render_WithVariants_RendersAPicture(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (html, log) = await RenderAsync(
            Parameters("hero"),
            PictureMarkupTests.Variant("media/_variants/photo.jpg/hero-320.webp"),
            PictureMarkupTests.Variant("media/_variants/photo.jpg/hero-320.avif")
        );

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).Contains("<picture>");
            _ = await Assert.That(html).Contains("width=\"320\" height=\"160\"");
            _ = await Assert.That(log.Messages).IsEmpty();
        }
    }

    [Test]
    public async Task Render_WithAnUnknownPlacement_RendersThePlainOriginalAndLogsOneWarning(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (html, log) = await RenderAsync(
            Parameters("nope"),
            PictureMarkupTests.Variant("media/_variants/photo.jpg/hero-320.webp")
        );

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("<picture");
            _ = await Assert.That(html).Contains("src=\"/media/photo.jpg\"");
            _ = await Assert.That(log.Messages.Count).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Render_WithoutVariants_RendersThePlainOriginal(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (html, log) = await RenderAsync(Parameters("hero"));

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("<picture");
            _ = await Assert.That(log.Messages).IsEmpty();
        }
    }

    [Test]
    public async Task Render_WithEagerSizesAndClass_PassesThemOn(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parameters = Parameters("hero");
        parameters["Eager"] = true;
        parameters["Sizes"] = "50vw";
        parameters["Class"] = "banner";

        var (html, _) = await RenderAsync(parameters);

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).Contains("loading=\"eager\"");
            _ = await Assert.That(html).Contains("class=\"banner\"");
        }
    }
}
