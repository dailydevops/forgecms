namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using NetEvolve.ForgeCMS.Search;

public sealed class SearchTextExtractorTests
{
    private static string Words(string markdown) => SearchTextExtractor.Extract(markdown, 100_000, out _);

    [Test]
    public async Task Prose_IsPlainText_WithoutMarkdownSyntax()
    {
        var text = Words(
            "# Heading one\n\nSome *emphasis* and **strong** and [a link](https://example.test/x).\n\n- item alpha\n- item beta\n"
        );

        _ = await Assert.That(text).Contains("Heading one");
        _ = await Assert.That(text).Contains("emphasis");
        _ = await Assert.That(text).Contains("a link");
        _ = await Assert.That(text).Contains("item beta");
        _ = await Assert.That(text).DoesNotContain("*");
        _ = await Assert.That(text).DoesNotContain("example.test");
        _ = await Assert.That(text).DoesNotContain("#");
    }

    [Test]
    public async Task FencedCode_IsIndexed_WithoutFenceMarkersAndLanguageTag()
    {
        var text = Words("```csharp\nvar zebraValue = 1;\n```\n\n~~~\nplain tilde zebra\n~~~\n");

        _ = await Assert.That(text).Contains("zebraValue");
        _ = await Assert.That(text).Contains("plain tilde zebra");
        _ = await Assert.That(text).DoesNotContain("```");
        _ = await Assert.That(text).DoesNotContain("~~~");
        _ = await Assert.That(text).DoesNotContain("csharp");
    }

    [Test]
    public async Task IndentedCode_AndInlineCode_AreIndexed()
    {
        var text = Words("Intro\n\n    indentedSnippet()\n\nUse `inlineCall()` here.\n");

        _ = await Assert.That(text).Contains("indentedSnippet()");
        _ = await Assert.That(text).Contains("inlineCall()");
        _ = await Assert.That(text).DoesNotContain("`");
    }

    [Test]
    public async Task FrontMatter_IsNotIndexed()
    {
        var text = Words("---\ntitle: Secret front matter\ndraft: true\n---\n\nBody text.\n");

        _ = await Assert.That(text).Contains("Body text");
        _ = await Assert.That(text).DoesNotContain("Secret");
        _ = await Assert.That(text).DoesNotContain("draft");
    }

    [Test]
    public async Task RawHtml_IsNotIndexed_BlockAndInline()
    {
        var text = Words(
            "<div class=\"hidden\">blockhtmlword</div>\n\nBefore <span class=\"attrword\">visible inner</span> after.\n\n<script>alert('scriptword')</script>\n"
        );

        _ = await Assert.That(text).Contains("Before");
        _ = await Assert.That(text).Contains("after");
        _ = await Assert.That(text).DoesNotContain("blockhtmlword");
        _ = await Assert.That(text).Contains("visible inner");
        _ = await Assert.That(text).DoesNotContain("attrword");
        _ = await Assert.That(text).DoesNotContain("span");
        _ = await Assert.That(text).DoesNotContain("scriptword");
        _ = await Assert.That(text).DoesNotContain("<");
    }

    [Test]
    public async Task Directives_AreNotIndexed_LeafAndContainer()
    {
        var text = Words(
            "Visible one.\n\n::note{text=\"leafsecret\"}\n\n::: warning\ncontainersecret\n:::\n\nVisible two.\n"
        );

        _ = await Assert.That(text).Contains("Visible one");
        _ = await Assert.That(text).Contains("Visible two");
        _ = await Assert.That(text).DoesNotContain("leafsecret");
        _ = await Assert.That(text).DoesNotContain("containersecret");
        _ = await Assert.That(text).DoesNotContain("note");
    }

    [Test]
    public async Task HostileContent_StaysPlainText()
    {
        var text = Words(
            "[x](javascript:alert(1)) ![img alt text](data:text/html;base64,AAAA)\n\n&lt;b&gt;entity&lt;/b&gt;\n"
        );

        _ = await Assert.That(text).Contains("x");
        _ = await Assert.That(text).Contains("img alt text");
        _ = await Assert.That(text).DoesNotContain("javascript");
        _ = await Assert.That(text).DoesNotContain("base64");
    }

    [Test]
    public async Task Text_IsCutAtTheLimit_AndReported()
    {
        var text = SearchTextExtractor.Extract(string.Concat(Enumerable.Repeat("word ", 100)), 50, out var cut);

        _ = await Assert.That(cut).IsTrue();
        _ = await Assert.That(text.Length).IsLessThanOrEqualTo(50);
    }

    [Test]
    public async Task Text_WithinTheLimit_IsNotCut()
    {
        _ = SearchTextExtractor.Extract("short text", 50, out var cut);

        _ = await Assert.That(cut).IsFalse();
    }

    [Test]
    public async Task DeepNesting_IsRefused_WithAnException_NotAStackOverflow()
    {
        var markdown = new string('>', 20_000) + " deepword\n";

        _ = await Assert.That(() => Words(markdown)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Cut_NeverSplitsASurrogatePair()
    {
        var text = SearchTextExtractor.Extract(string.Concat(Enumerable.Repeat("\U0001F600", 40)), 11, out var cut);

        _ = await Assert.That(cut).IsTrue();
        _ = await Assert.That(text.Length % 2).IsEqualTo(0);
    }
}
