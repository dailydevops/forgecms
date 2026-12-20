namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class OverviewContractTests
{
    [Test]
    public async Task HeadModelTerm_DefaultsToNull_AndCanBeSet()
    {
        _ = await Assert.That(new HeadModel().Term).IsNull();
        _ = await Assert.That((new HeadModel { Term = TermKind.Category }).Term).IsEqualTo(TermKind.Category);
    }

    [Test]
    public async Task AuthorOverview_IsAnOptionalSlot()
    {
        _ = await Assert.That(typeof(AuthorOverview).IsDefined(typeof(OptionalSlotAttribute), false)).IsTrue();
        _ = await Assert.That(typeof(AuthorOverview).IsAbstract).IsTrue();
    }

    [Test]
    public async Task AuthorOverviewModel_CarriesTitleAndAuthors()
    {
        var url = new Uri("/authors/a/", UriKind.Relative);
        var model = new AuthorOverviewModel("Authors", [new AuthorOverviewItem("A", url, 2)]);

        _ = await Assert.That(model.Title).IsEqualTo("Authors");
        _ = await Assert.That(model.Authors[0]).IsEqualTo(new AuthorOverviewItem("A", url, 2));
    }
}
