namespace NetEvolve.ForgeCMS.Tests.Integration.Placements;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

public class DefaultThemePlacementsTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new() { WriteIndented = true };

    [Test]
    public async Task Catalog_HostWithDefaultTheme_ContainsThemePlacements(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>();
        using var provider = services.BuildServiceProvider();

        var catalog = provider.GetRequiredService<IPlacementCatalog>();
        var json = System.Text.Json.JsonSerializer.Serialize(
            catalog.All.Select(p => new
            {
                p.Name,
                AspectRatio = p.AspectRatio.ToString(),
                p.Sizes,
            }),
            Json
        );

        _ = await Assert.That(catalog.TryGet("post-card", out _)).IsTrue();
        _ = await Verify(json, "json");
    }
}
