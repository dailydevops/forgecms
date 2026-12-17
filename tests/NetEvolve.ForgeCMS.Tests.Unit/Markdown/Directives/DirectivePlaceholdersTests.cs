namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using NetEvolve.ForgeCMS.Markdown.Directives;

public class DirectivePlaceholdersTests
{
    [Test]
    public async Task Enumerate_NoPlaceholder_ReturnsEmpty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(DirectivePlaceholders.Enumerate("<p>text</p>")).IsEmpty();
        _ = await Assert.That(DirectivePlaceholders.Enumerate(string.Empty)).IsEmpty();
    }

    [Test]
    public async Task Enumerate_Null_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => DirectivePlaceholders.Enumerate(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Enumerate_TwoSiblingsAndNested_ReturnsTopLevelWithPositions(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string first =
            "<forge-directive name=\"note\" attr-kind=\"a\"><forge-directive name=\"note\"></forge-directive></forge-directive>";
        const string second = "<forge-directive name=\"x-1\" attr-A=\"1\" attr-b=\"&lt;\"></forge-directive>";
        var fragment = "<p>t</p>" + first + "\n" + second;

        var found = DirectivePlaceholders.Enumerate(fragment);

        _ = await Assert.That(found.Count).IsEqualTo(2);
        _ = await Assert.That(found[0].Name).IsEqualTo("note");
        _ = await Assert.That(found[0].InnerHtml).IsEqualTo("<forge-directive name=\"note\"></forge-directive>");
        _ = await Assert.That(found[0].Start).IsEqualTo(8);
        _ = await Assert.That(found[0].Length).IsEqualTo(first.Length);
        _ = await Assert.That(found[1].Name).IsEqualTo("x-1");
        _ = await Assert.That(found[1].Attributes["a"]).IsEqualTo("1");
        _ = await Assert.That(found[1].Attributes["b"]).IsEqualTo("<");
        _ = await Assert.That(fragment.Substring(found[1].Start, found[1].Length)).IsEqualTo(second);
        _ = await Assert.That(DirectivePlaceholders.Enumerate(found[0].InnerHtml).Count).IsEqualTo(1);
    }

    [Test]
    [Arguments("<forge-directive name=\"note\">never closed")]
    [Arguments("<forge-directive name=\"note\"")]
    [Arguments("<forge-directive attr-a=\"1\"></forge-directive>")]
    public async Task Enumerate_Malformed_IsSkipped(string fragment, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(DirectivePlaceholders.Enumerate(fragment)).IsEmpty();
    }
}
