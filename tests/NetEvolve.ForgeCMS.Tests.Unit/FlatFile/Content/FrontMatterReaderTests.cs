namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Content;

using NetEvolve.ForgeCMS.FlatFile.Content;

public class FrontMatterReaderTests
{
    [Test]
    public async Task Read_NoFrontMatter_ReturnsWholeTextAsBody()
    {
        var doc = FrontMatterReader.Read("# Hello\n");

        _ = await Assert.That(doc.Body).IsEqualTo("# Hello\n");
        _ = await Assert.That(doc.Values).IsEmpty();
        _ = await Assert.That(doc.Title).IsNull();
        _ = await Assert.That(doc.Draft).IsFalse();
    }

    [Test]
    public async Task Read_TypedKeys_MapToFieldsAndStayOutOfMetadata()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var text =
            $"---\nid: {id}\ntitle: Release 1.0\ndate: 2027-01-15T10:30:00+02:00\norder: 3\ndraft: true\ntags: [a, b]\nfeatured: true\ncount: 5\nratio: 1.5\nnone: ~\nnote: \"true\"\nnested:\n  k: v\n---\nBody\n";

        var doc = FrontMatterReader.Read(text);

        _ = await Assert.That(doc.Id).IsEqualTo(id);
        _ = await Assert.That(doc.Title).IsEqualTo("Release 1.0");
        _ = await Assert.That(doc.Date).IsEqualTo(new DateTimeOffset(2027, 1, 15, 10, 30, 0, TimeSpan.FromHours(2)));
        _ = await Assert.That(doc.Order).IsEqualTo(3);
        _ = await Assert.That(doc.Draft).IsTrue();
        _ = await Assert.That(doc.Body).IsEqualTo("Body\n");
        _ = await Assert.That(doc.Values.ContainsKey("title")).IsTrue();
        _ = await Assert.That(doc.Metadata.ContainsKey("title")).IsFalse();
        _ = await Assert.That(doc.Metadata.ContainsKey("id")).IsFalse();
        _ = await Assert.That((bool)doc.Metadata["featured"]!).IsTrue();
        _ = await Assert.That(doc.Metadata["count"]).IsEqualTo(5L);
        _ = await Assert.That(doc.Metadata["ratio"]).IsEqualTo(1.5d);
        _ = await Assert.That(doc.Metadata["none"]).IsNull();
        _ = await Assert.That(doc.Metadata["note"]).IsEqualTo("true");
        _ = await Assert.That(((IReadOnlyList<object?>)doc.Metadata["tags"]!)[1]).IsEqualTo("b");
        _ = await Assert.That(((IReadOnlyDictionary<string, object?>)doc.Metadata["nested"]!)["k"]).IsEqualTo("v");
    }

    [Test]
    public async Task Read_DateOnly_IsUtcMidnight()
    {
        var doc = FrontMatterReader.Read("---\ndate: 2027-01-15\n---\n");

        _ = await Assert.That(doc.Date).IsEqualTo(new DateTimeOffset(2027, 1, 15, 0, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Read_ByteOrderMarkAndCrLf_AreHandled()
    {
        var doc = FrontMatterReader.Read("\uFEFF---\r\ntitle: A\r\n---\r\nBody\r\n");

        _ = await Assert.That(doc.Title).IsEqualTo("A");
        _ = await Assert.That(doc.Body).IsEqualTo("Body\r\n");
    }

    [Test]
    public async Task Read_EmptyFrontMatter_ReturnsEmptyValues()
    {
        var doc = FrontMatterReader.Read("---\n---\nBody");

        _ = await Assert.That(doc.Values).IsEmpty();
        _ = await Assert.That(doc.Body).IsEqualTo("Body");
    }

    [Test]
    public async Task Read_ClosingDelimiterAtEndWithoutNewline_HasEmptyBody()
    {
        var doc = FrontMatterReader.Read("---\ntitle: A\n---");

        _ = await Assert.That(doc.Title).IsEqualTo("A");
        _ = await Assert.That(doc.Body).IsEmpty();
    }

    [Test]
    public async Task Read_HorizontalRuleInBody_IsNotFrontMatter()
    {
        var doc = FrontMatterReader.Read("Text\n---\nMore\n");

        _ = await Assert.That(doc.Values).IsEmpty();
    }

    [Test]
    public async Task Read_NotClosed_ThrowsWithLine()
    {
        var ex = Assert.Throws<FrontMatterException>(() => FrontMatterReader.Read("---\ntitle: A\n"));

        _ = await Assert.That(ex.Line).IsEqualTo(1);
    }

    [Test]
    public async Task Read_NotClosedAndNoTrailingNewline_Throws()
    {
        var ex = Assert.Throws<FrontMatterException>(() => FrontMatterReader.Read("---\ntitle: A"));

        _ = await Assert.That(ex.Line).IsEqualTo(1);
    }

    [Test]
    public async Task Read_InvalidYaml_ThrowsWithFilePosition()
    {
        var ex = Assert.Throws<FrontMatterException>(() => FrontMatterReader.Read("---\ntitle: A\nbad: [1, 2\n---\n"));

        _ = await Assert.That(ex.Line).IsGreaterThanOrEqualTo(3);
        _ = await Assert.That(ex.Column).IsGreaterThan(0);
    }

    [Test]
    [Arguments("---\n- a\n- b\n---\n", 2)]
    [Arguments("---\nid: not-a-guid\n---\n", 2)]
    [Arguments("---\ntitle: [a]\n---\n", 2)]
    [Arguments("---\ndate: yesterday\n---\n", 2)]
    [Arguments("---\ndate: [1]\n---\n", 2)]
    [Arguments("---\norder: abc\n---\n", 2)]
    [Arguments("---\norder: 99999999999\n---\n", 2)]
    [Arguments("---\norder: [1]\n---\n", 2)]
    [Arguments("---\ndraft: maybe\n---\n", 2)]
    [Arguments("---\nok: 1\ndraft: [x]\n---\n", 3)]
    [Arguments("---\n? [a]\n: b\n---\n", 2)]
    public async Task Read_WrongType_ThrowsAtLine(string text, int line)
    {
        var ex = Assert.Throws<FrontMatterException>(() => FrontMatterReader.Read(text));

        _ = await Assert.That(ex.Line).IsEqualTo(line);
    }

    [Test]
    public async Task Read_AliasAndMergeValues_AreResolvedAsPlainData()
    {
        var doc = FrontMatterReader.Read("---\nbase: &b\n  k: v\ncopy: *b\n---\n");

        _ = await Assert.That(((IReadOnlyDictionary<string, object?>)doc.Metadata["copy"]!)["k"]).IsEqualTo("v");
    }
}
