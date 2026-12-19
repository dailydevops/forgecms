namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

public class OptionalSlotComponentTests
{
    private static readonly Type[] ThemeOptional =
    [
        typeof(AuthorBox),
        typeof(PageToc),
        typeof(ReadingTime),
        typeof(RelatedPosts),
        typeof(SeriesNavigation),
        typeof(PostNavigation),
        typeof(LanguageSwitcher),
        typeof(SearchForm),
        typeof(SearchResults),
    ];

    private static readonly Uri Url = new("/p", UriKind.Relative);

    [Test]
    public async Task Theme_RegistersExactlyTheOptionalComponents_Once()
    {
        var registry = new RecordingRegistry();
        new DefaultTheme().Configure(registry);

        var optional = registry.Slots.Where(s => s.IsDefined(typeof(OptionalSlotAttribute), false)).ToList();

        _ = await Assert.That(optional.Count).IsEqualTo(9);
        _ = await Assert.That(optional.Distinct().Count()).IsEqualTo(9);
        foreach (var slot in ThemeOptional)
        {
            _ = await Assert.That(optional).Contains(slot);
        }

        _ = await Assert.That(registry.Slots.Distinct().Count()).IsEqualTo(registry.Slots.Count);
        _ = await Assert.That(registry.Slots.Count).IsEqualTo(21);
    }

    [Test]
    public async Task EmptyComponents_RenderNothing()
    {
        var models = new Dictionary<Type, ForgeModel>
        {
            [typeof(AuthorBox)] = new AuthorBoxModel([new AuthorProfile("Jane", Url)]),
            [typeof(PageToc)] = new PageTocModel([new TocEntry("a", "A", 2)]),
            [typeof(ReadingTime)] = new ReadingTimeModel(3, 600),
            [typeof(RelatedPosts)] = new RelatedPostsModel([]),
            [typeof(SeriesNavigation)] = new SeriesNavigationModel("S", [new SeriesEntry("A", Url, true)]),
            [typeof(PostNavigation)] = new PostNavigationModel(new NavigationItem("A", Url), null),
            [typeof(LanguageSwitcher)] = new LanguageSwitcherModel([new LanguageLink("de", "Deutsch", Url, false)]),
        };

        foreach (var (slot, model) in models)
        {
            _ = await Assert.That(await ThemeRender.SlotAsync(slot, model)).IsEqualTo(string.Empty);
        }
    }

    private sealed class RecordingRegistry : IForgeTemplateRegistry
    {
        public List<Type> Slots { get; } = [];

        public IForgeTemplateRegistry Use<TSlot, TComponent>()
            where TSlot : ComponentBase
            where TComponent : TSlot
        {
            Slots.Add(typeof(TSlot));
            return this;
        }
    }
}
