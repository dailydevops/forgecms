namespace NetEvolve.ForgeCMS.Tests.Unit.Documents;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

public class RouteDescriptionTests
{
    [Test]
    public async Task Describe_NamesWhatHoldsTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var overview = new SectionOverviewRoute("posts", new ContentPath("pages/posts"), "Posts", null);

        _ = await Assert.That(RouteResolver.Describe(overview)).IsEqualTo("the overview of the collection posts");
        _ = await Assert
            .That(RouteResolver.Describe(new RouteRedirect("/about", false)))
            .IsEqualTo("an alias of /about");
        _ = await Assert.That(RouteResolver.Describe(RouteNotFound.Instance)).IsEqualTo("other content");
    }
}
