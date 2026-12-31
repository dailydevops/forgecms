namespace NetEvolve.ForgeCMS.Tests.Unit.ReadingAids;

using NetEvolve.ForgeCMS.ReadingAids;

public class RenderedHtmlTests
{
    [Test]
    public async Task Headings_Levels2To4_WithSafeIds_AreRead_InDocumentOrder()
    {
        var scan = RenderedHtml.Scan(
            "<h1 id=\"top\">Top</h1><h2 id=\"a\">A</h2><p>x</p><h3 id=\"b\">B</h3><h4 id=\"c\">C</h4><h5 id=\"d\">D</h5><h6 id=\"e\">E</h6>"
        );

        _ = await Assert
            .That(scan.Headings.Select(h => (h.Id, h.Text, h.Level)).ToArray())
            .IsEquivalentTo(new[] { ("a", "A", 2), ("b", "B", 3), ("c", "C", 4) });
        _ = await Assert.That(scan.Cut).IsFalse();
    }

    [Test]
    public async Task Headings_InsideDirectivePlaceholders_Count()
    {
        var scan = RenderedHtml.Scan(
            "<forge-directive name=\"note\" attr-kind=\"warning\"><h2 id=\"in\">Inside</h2></forge-directive><h2 id=\"out\">Outside</h2>"
        );

        _ = await Assert.That(string.Join(",", scan.Headings.Select(h => h.Id))).IsEqualTo("in,out");
    }

    [Test]
    [Arguments("<h2>No id</h2>")]
    [Arguments("<h2 id=\"\">Empty id</h2>")]
    [Arguments("<h2 id=\"bad id\">Space</h2>")]
    [Arguments("<h2 id=\"a&quot;b\">Entity</h2>")]
    [Arguments("<h2 id='-'>dash</h2>")]
    [Arguments("<h2 id=\"javascript:alert(1)\">Colon</h2>")]
    [Arguments("<h2 id=\"empty\">   </h2>")]
    [Arguments("<h2 id=\"empty\"><em></em></h2>")]
    public async Task Headings_WithoutSafeId_OrWithoutText_AreLeftOut(string html)
    {
        var scan = RenderedHtml.Scan(html);

        _ = await Assert.That(scan.Headings).IsEmpty();
    }

    [Test]
    public async Task Headings_WithDuplicateId_KeepTheFirst()
    {
        var scan = RenderedHtml.Scan("<h2 id=\"a\">One</h2><h2 id=\"a\">Two</h2>");

        _ = await Assert.That(string.Join(",", scan.Headings.Select(h => h.Text))).IsEqualTo("One");
    }

    [Test]
    public async Task HeadingText_IsPlainText_TagsRemoved_EntitiesDecoded_NotEncoded()
    {
        var scan = RenderedHtml.Scan(
            "<h2 id=\"x\">Use <em>the</em> &lt;script&gt;alert(1)&lt;/script&gt; &amp; <code>a&lt;b</code><script>evil()</script> end</h2>"
        );

        // Tags are gone, the entities are decoded; the template encodes the text when it writes it.
        _ = await Assert.That(scan.Headings.Single().Text).IsEqualTo("Use the <script>alert(1)</script> & a<b end");
    }

    [Test]
    public async Task HeadingText_CollapsesWhitespace_AndRemovesControlCharacters()
    {
        var scan = RenderedHtml.Scan("<h2 id=\"x\">\n  A \t\u0000 B\u0007\n</h2>");

        _ = await Assert.That(scan.Headings.Single().Text).IsEqualTo("A B");
    }

    [Test]
    public async Task HeadingText_IsCutAt200Characters_AndMarksTheScanCut()
    {
        var scan = RenderedHtml.Scan($"<h2 id=\"long\">{new string('a', 500)}</h2>");

        _ = await Assert.That(scan.Headings.Single().Text.Length).IsEqualTo(200);
        _ = await Assert.That(scan.Cut).IsTrue();
    }

    [Test]
    public async Task HeadingText_OfExactly200Characters_IsNotCut()
    {
        var scan = RenderedHtml.Scan($"<h2 id=\"long\">{new string('a', 200)}</h2>");

        _ = await Assert.That(scan.Headings.Single().Text.Length).IsEqualTo(200);
        _ = await Assert.That(scan.Cut).IsFalse();
    }

    [Test]
    public async Task Headings_BeyondThe100thEntry_AreCut()
    {
        var html = string.Concat(Enumerable.Range(1, 130).Select(n => $"<h2 id=\"h{n}\">H{n}</h2>"));

        var scan = RenderedHtml.Scan(html);

        _ = await Assert.That(scan.Headings.Count).IsEqualTo(100);
        _ = await Assert.That(scan.Headings[^1].Id).IsEqualTo("h100");
        _ = await Assert.That(scan.Cut).IsTrue();
    }

    [Test]
    public async Task Headings_InsideScriptStyleAndComments_AreNotHeadings()
    {
        var scan = RenderedHtml.Scan(
            "<script><h2 id=\"s\">S</h2></script><style><h2 id=\"t\">T</h2></style><!-- <h2 id=\"c\">C</h2> --><h2 id=\"ok\">Ok</h2>"
        );

        _ = await Assert.That(string.Join(",", scan.Headings.Select(h => h.Id))).IsEqualTo("ok");
    }

    [Test]
    public async Task AttributeValue_WithGreaterThanSign_DoesNotEndTheTag()
    {
        var scan = RenderedHtml.Scan("<h2 title=\"a>b\" id=\"q\">Quoted</h2>");

        _ = await Assert.That(scan.Headings.Single().Id).IsEqualTo("q");
        _ = await Assert.That(scan.Headings.Single().Text).IsEqualTo("Quoted");
    }

    [Test]
    [Arguments("<")]
    [Arguments("<h2")]
    [Arguments("<h2 id=\"a")]
    [Arguments("<h2 id=\"a\">never closed")]
    [Arguments("</")]
    [Arguments("<!--")]
    [Arguments("<!")]
    [Arguments("<script>")]
    [Arguments("<a b='c")]
    [Arguments("<<<<<<h2 id=x>>>>>")]
    [Arguments("&")]
    [Arguments("&#99999999999;&#xZZ;&bogus;")]
    public async Task BrokenMarkup_NeverThrows_AndGivesNoHeading(string html)
    {
        var scan = RenderedHtml.Scan(html);

        _ = await Assert.That(scan.Headings).IsEmpty();
    }

    // The budget is CPU time of the process, not wall clock, and the test runs alone: a busy machine only makes it wait,
    // while a scan that is not linear still burns far more than the budget on inputs of this size.
    [Test]
    [NotInParallel]
    public async Task HostileInput_RunsInLinearTime()
    {
        var inputs = new[]
        {
            string.Concat(Enumerable.Repeat("<h2 id=\"a\" ", 200_000)),
            string.Concat(Enumerable.Repeat("<", 800_000)),
            string.Concat(Enumerable.Repeat("<h2 id=a>", 200_000)),
            "<h2 id=\"a\">" + new string('x', 8_000_000),
            string.Concat(Enumerable.Repeat("<!--", 400_000)),
            string.Concat(Enumerable.Repeat("<script>", 400_000)),
            string.Concat(Enumerable.Repeat("&amp;", 800_000)),
        };

        var before = Environment.CpuUsage.TotalTime;
        foreach (var input in inputs)
        {
            _ = RenderedHtml.Scan(input);
        }

        _ = await Assert.That(Environment.CpuUsage.TotalTime - before).IsLessThan(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task Words_AreCountedOverTheRenderedText_CodeIncluded_TagsNot()
    {
        var scan = RenderedHtml.Scan(
            "<p>One two <em>three</em></p>\n<pre><code>four five</code></pre>\n<p title=\"not counted\">six&nbsp;seven</p>"
        );

        _ = await Assert.That(scan.WordCount).IsEqualTo(7);
    }

    [Test]
    [Arguments("<hr><img src=\"a.png\" alt=\"not text\"> -- ")]
    [Arguments("")]
    public async Task Words_AFragmentWithoutText_IsZero(string html) =>
        _ = await Assert.That(RenderedHtml.Scan(html).WordCount).IsEqualTo(0);

    [Test]
    public async Task Words_AreSeparatedByBlockTags_NotByInlineTags()
    {
        _ = await Assert.That(RenderedHtml.Scan("<p>a</p><p>b</p>c<br>d<td>e</td><td>f</td>").WordCount).IsEqualTo(6);
        _ = await Assert.That(RenderedHtml.Scan("in<em>side</em> <a href=\"/x\">li</a>nk").WordCount).IsEqualTo(2);
    }

    [Test]
    public async Task Words_CountHeadingsToo() =>
        _ = await Assert.That(RenderedHtml.Scan("<h2 id=\"a\">Two words</h2><p>and three</p>").WordCount).IsEqualTo(4);

    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 1)]
    [Arguments(200, 1)]
    [Arguments(201, 2)]
    [Arguments(401, 3)]
    public async Task ReadingTime_RoundsUp_WithAMinimumOfOne_AndNoneForNoWords(int words, int minutes)
    {
        var model = RenderedHtml.ReadingTime(words);

        _ = await Assert.That(model?.Minutes ?? 0).IsEqualTo(minutes);
        _ = await Assert.That(model is null).IsEqualTo(words == 0);
        _ = await Assert.That(model?.WordCount ?? 0).IsEqualTo(words);
    }
}
