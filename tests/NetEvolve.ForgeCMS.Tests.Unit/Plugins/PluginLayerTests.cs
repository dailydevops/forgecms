namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Theming;
using NetEvolve.ForgeCMS.Theming;

/// <summary>Core defaults, theme, plugins, host: the later layer wins, whatever the order of the calls.</summary>
public class PluginLayerTests
{
    private enum Layer
    {
        Core,
        Theme,
        Plugin,
        Host,
    }

    private static readonly Dictionary<Layer, Type> Components = new()
    {
        [Layer.Core] = typeof(CoreComments),
        [Layer.Theme] = typeof(ThemeComments),
        [Layer.Plugin] = typeof(PluginComments),
        [Layer.Host] = typeof(HostComments),
    };

    // The required slots of the contract, as the lowest layer, so the registry validates.
    private static void WithBaseSlots(IForgeCmsBuilder builder) =>
        _ = builder.ConfigureServices(s =>
            s.Configure<ForgeTemplateOptions>(o => o.CoreDefaults.Add(new TestTheme().Configure))
        );

    private static void Apply(IForgeCmsBuilder builder, Layer layer)
    {
        switch (layer)
        {
            case Layer.Core:
                _ = builder.ConfigureServices(s =>
                    s.Configure<ForgeTemplateOptions>(o => o.CoreDefaults.Add(r => r.Use<Comments, CoreComments>()))
                );
                break;
            case Layer.Theme:
                _ = builder.AddForgeCmsTheme<CommentsTheme>();
                break;
            case Layer.Plugin:
                _ = builder.AddForgeCmsPlugin<CommentsPlugin>();
                break;
            default:
                _ = builder.ReplaceTemplate<Comments, HostComments>();
                break;
        }
    }

    private static IEnumerable<Layer[]> Permutations(Layer[] items)
    {
        if (items.Length <= 1)
        {
            yield return items;
            yield break;
        }

        for (var i = 0; i < items.Length; i++)
        {
            var rest = items.Where((_, index) => index != i).ToArray();
            foreach (var tail in Permutations(rest))
            {
                yield return [items[i], .. tail];
            }
        }
    }

    private static IEnumerable<Layer[]> NonEmptySubsets()
    {
        var all = Enum.GetValues<Layer>();
        for (var mask = 1; mask < 1 << all.Length; mask++)
        {
            yield return [.. all.Where((_, index) => (mask & (1 << index)) != 0)];
        }
    }

    [Test]
    public async Task EverySubsetInEveryCallOrder_HighestLayerWins()
    {
        var checkedCombinations = 0;
        foreach (var subset in NonEmptySubsets())
        {
            var expected = Components[subset.Max()];
            foreach (var order in Permutations(subset))
            {
                var services = new ServiceCollection().AddLogging();
                var builder = services.AddForgeCms().UseTempAuditDirectory();
                WithBaseSlots(builder);
                foreach (var layer in order)
                {
                    Apply(builder, layer);
                }

                using var provider = services.BuildServiceProvider();
                var actual = provider.GetRequiredService<ForgeTemplateRegistry>().Resolve(typeof(Comments));

                _ = await Assert.That(actual).IsEqualTo(expected);
                checkedCombinations++;
            }
        }

        // 4 singles + 6 pairs * 2 + 4 triples * 6 + 1 quadruple * 24
        _ = await Assert.That(checkedCombinations).IsEqualTo(64);
    }

    [Test]
    public async Task HostDirective_BeatsPluginDirective_InEveryOrder()
    {
        foreach (var pluginFirst in new[] { true, false })
        {
            var services = new ServiceCollection().AddLogging();
            var builder = services.AddForgeCms().UseTempAuditDirectory();
            WithBaseSlots(builder);
            if (pluginFirst)
            {
                _ = builder.AddForgeCmsPlugin<SamplePlugin>().ReplaceTemplate<WidgetStamp, OtherStampBridge>();
            }
            else
            {
                _ = builder.ReplaceTemplate<WidgetStamp, OtherStampBridge>().AddForgeCmsPlugin<SamplePlugin>();
            }

            using var provider = services.BuildServiceProvider();

            _ = await Assert
                .That(provider.GetRequiredService<ForgeTemplateRegistry>().Resolve(typeof(WidgetStamp)))
                .IsEqualTo(typeof(OtherStampBridge));
        }
    }
}
