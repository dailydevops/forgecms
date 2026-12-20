namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class HeadModelContractTests
{
    [Test]
    public async Task NewMembers_HaveEmptyDefaults()
    {
        var head = new HeadModel();

        _ = await Assert.That(head.Title).IsEmpty();
        _ = await Assert.That(head.SiteName).IsEmpty();
        _ = await Assert.That(head.Language).IsEmpty();
        _ = await Assert.That(head.Kind).IsEqualTo(HeadPageKind.Page);
        _ = await Assert.That(head.Url).IsNull();
        _ = await Assert.That(head.Image).IsNull();
        _ = await Assert.That(head.Modified).IsNull();
        _ = await Assert.That(head.IsDraft).IsFalse();
    }

    [Test]
    public async Task HeadPageKind_HasTheDocumentedValuesInOrder()
    {
        _ = await Assert
            .That(Enum.GetNames<HeadPageKind>())
            .IsEquivalentTo([
                "Page",
                "Article",
                "Home",
                "Overview",
                "TermPage",
                "TermOverview",
                "Author",
                "AuthorOverview",
                "Search",
                "NotFound",
            ]);
        _ = await Assert.That(Enum.GetValues<HeadPageKind>().Cast<int>()).IsEquivalentTo(Enumerable.Range(0, 10));
    }

    [Test]
    public async Task Members_CanBeSet_AndCopied()
    {
        var url = new Uri("https://example.test/a");
        var modified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var head = new HeadModel
        {
            Title = "T",
            SiteName = "S",
            Language = "en",
            Kind = HeadPageKind.Article,
            Url = url,
            Image = url,
            Modified = modified,
            IsDraft = true,
        };
        var copy = head with { Title = "U" };

        _ = await Assert.That(copy.Title).IsEqualTo("U");
        _ = await Assert.That(copy.Kind).IsEqualTo(HeadPageKind.Article);
        _ = await Assert.That(copy.Url).IsEqualTo(url);
        _ = await Assert.That(copy.Modified).IsEqualTo(modified);
        _ = await Assert.That(copy.IsDraft).IsTrue();
    }
}
