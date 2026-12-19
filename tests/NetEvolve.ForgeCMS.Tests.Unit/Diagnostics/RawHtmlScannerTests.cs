namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using NetEvolve.ForgeCMS.Diagnostics;

public class RawHtmlScannerTests
{
    private static List<RawHtmlReference> Scan(string html, int max = 100) => Scan(html, max, out _);

    private static List<RawHtmlReference> Scan(string html, int max, out bool limit)
    {
        var found = new List<RawHtmlReference>();
        limit = RawHtmlScanner.Scan(html, found, max);
        return found;
    }

    [Test]
    [Arguments("<img src=\"a.png\">", "img", "src", "a.png")]
    [Arguments("<a href='/x'>t</a>", "a", "href", "/x")]
    [Arguments("<source src=a.webm>", "source", "src", "a.webm")]
    [Arguments("<video poster=\"p.png\"></video>", "video", "poster", "p.png")]
    [Arguments("<video src=\"v.mp4\"></video>", "video", "src", "v.mp4")]
    [Arguments("<audio src=\"s.mp3\">", "audio", "src", "s.mp3")]
    [Arguments("<link rel=\"stylesheet\" href=\"/media/s.css\">", "link", "href", "/media/s.css")]
    [Arguments("<IMG SRC=\"A.png\">", "img", "src", "A.png")]
    [Arguments("<img\n  src = \"a.png\"\n/>", "img", "src", "a.png")]
    public async Task EachElementAndAttributeOfTheList_IsFound(
        string html,
        string element,
        string attribute,
        string value,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan(html);

        _ = await Assert.That(found.Count).IsEqualTo(1);
        _ = await Assert.That(found[0].Element).IsEqualTo(element);
        _ = await Assert.That(found[0].Attribute).IsEqualTo(attribute);
        _ = await Assert.That(found[0].Value).IsEqualTo(value);
    }

    [Test]
    [Arguments("<script src=\"a.js\"></script>")]
    [Arguments("<iframe src=\"a.html\"></iframe>")]
    [Arguments("<object data=\"a.swf\"></object>")]
    [Arguments("<embed src=\"a.swf\">")]
    [Arguments("<form action=\"/x\"></form>")]
    [Arguments("<img onerror=\"x('a.png')\">")]
    [Arguments("<a name=\"x\">")]
    [Arguments("<img data-src=\"a.png\">")]
    [Arguments("<style>@import url(a.css); body{background:url(b.png)}</style>")]
    [Arguments("<script>var s='<img src=\"a.png\">';</script>")]
    [Arguments("<textarea><img src=\"a.png\"></textarea>")]
    [Arguments("<!-- <img src=\"a.png\"> -->")]
    [Arguments("<![CDATA[ <img src=\"a.png\"> ]]>")]
    [Arguments("<!DOCTYPE html><?php echo '<img src=a>' ?>")]
    [Arguments("</img src=\"a.png\">")]
    public async Task OtherElementsAttributes_AndNonMarkup_AreNotCounted(string html, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(Scan(html).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Srcset_IsSplitIntoItsCandidates(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan("<img srcset=\"small.png 480w, /media/big.png 2x ,huge.png,  last.png 1.5x\" src=\"x.png\">");

        _ = await Assert
            .That(found.Select(f => f.Value).ToArray())
            .IsEquivalentTo(["small.png", "/media/big.png", "huge.png", "last.png", "x.png"]);
        _ = await Assert.That(found.Count(f => f.Attribute == "srcset")).IsEqualTo(4);
    }

    [Test]
    public async Task Srcset_OfASourceElement_IsSplit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan("<source srcset=\"a.webp 1x,b.webp 2x\">");

        _ = await Assert.That(found.Select(f => f.Value).ToArray()).IsEquivalentTo(["a.webp", "b.webp"]);
    }

    [Test]
    public async Task DuplicateAttributes_FirstWins_LikeABrowser(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan("<img src=\"first.png\" SRC=\"second.png\">");

        _ = await Assert.That(found.Select(f => f.Value).ToArray()).IsEquivalentTo(["first.png"]);
    }

    [Test]
    public async Task SeveralTags_KeepTheirOffsets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var html = "text <img src=a.png>\n<a href=b>";
        var found = Scan(html);

        _ = await Assert.That(found.Select(f => f.Offset).ToArray()).IsEquivalentTo([5, 21]);
    }

    [Test]
    public async Task ValueWithoutValueOrEmpty_IsNotAReference(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(Scan("<img src> <img src=\"\"> <img src= > <a href=\"  \">").Count).IsEqualTo(0);
    }

    [Test]
    public async Task ALongValue_IsCutOneOverTheLimit_SoItIsInvalid(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan($"<img src=\"{new string('a', 1_000_000)}\"><a href=b>");

        _ = await Assert.That(found.Count).IsEqualTo(2);
        _ = await Assert.That(found[0].Value.Length).IsEqualTo(RawHtmlScanner.MaxValueLength + 1);
        _ = await Assert.That(found[1].Value).IsEqualTo("b");
    }

    [Test]
    public async Task ALongSrcset_IsOneInvalidReference(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan($"<img srcset=\"{string.Join(",", Enumerable.Repeat("a.png 1x", 1000))}\">");

        _ = await Assert.That(found.Count).IsEqualTo(1);
        _ = await Assert.That(found[0].Value.Length).IsEqualTo(RawHtmlScanner.MaxValueLength + 1);
    }

    [Test]
    public async Task TheLimit_StopsTheScan_AndIsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan(string.Concat(Enumerable.Repeat("<img src=a.png>", 50)), 10, out var limit);

        _ = await Assert.That(found.Count).IsEqualTo(10);
        _ = await Assert.That(limit).IsTrue();
    }

    [Test]
    public async Task ExactlyAtTheLimit_IsNotALimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var found = Scan(string.Concat(Enumerable.Repeat("<img src=a.png>", 10)), 10, out var limit);

        _ = await Assert.That(found.Count).IsEqualTo(10);
        _ = await Assert.That(limit).IsFalse();
    }

    [Test]
    [Arguments("<img src=\"a.png")]
    [Arguments("<img src='a.png")]
    [Arguments("<img src=")]
    [Arguments("<img")]
    [Arguments("<")]
    [Arguments("<<<<<img src=a.png>>>>")]
    [Arguments("<a <a <a href=x")]
    [Arguments("<!--")]
    [Arguments("<![CDATA[")]
    [Arguments("<script>")]
    [Arguments("<img src=\"a\"\0 \0href=\0>")]
    [Arguments("<img =\"\" ==== \"\" '''>")]
    [Arguments("<img srcset=\",,,, ,\">")]
    [Arguments("<img srcset=\"a.png 1x, , ,\">")]
    public async Task HostileInput_NeverThrows(string html, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(Scan(html).Count).IsGreaterThanOrEqualTo(0);
    }

    [Test]
    public async Task NestedLessThan_ReadsTheInnerTag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(Scan("<<img src=a.png>").Select(f => f.Value).ToArray()).IsEquivalentTo(["a.png"]);
    }

    [Test]
    public async Task AnUnclosedQuote_SwallowsTheRest_LikeABrowser(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(Scan("<a title=\"x <img src=a.png>").Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullCharacters_AreKeptInTheValue_SoTheTargetIsInvalid(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = Scan("<img src=\"a\0b.png\">");

        _ = await Assert.That(found[0].Value).IsEqualTo("a\0b.png");
    }

    // Not a timing assertion: the timeout only ends a scan that does not return (a quadratic or endless one).
    [Test]
    [Timeout(120_000)]
    public async Task LargeHostileInputs_AreScannedToTheEnd(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var inputs = new[]
        {
            string.Concat(Enumerable.Repeat("<img src=a.png>", 100_000)),
            string.Concat(Enumerable.Repeat("<a b=\"", 100_000)),
            new string('<', 1_000_000),
            "<a x=" + string.Concat(Enumerable.Repeat("'\"", 300_000)),
            string.Concat(Enumerable.Repeat("<a b=\"<img <a <!-- x=\" ", 50_000)),
            string.Concat(Enumerable.Repeat("<!--", 250_000)),
            string.Concat(Enumerable.Repeat("<script>", 150_000)),
            string.Concat(Enumerable.Repeat("<img srcset=\"\"", 100_000)),
        };

        var counts = inputs
            .Select(s =>
            {
                var found = new List<RawHtmlReference>();
                _ = RawHtmlScanner.Scan(s, found, int.MaxValue - 1);
                return found.Count;
            })
            .ToArray();

        _ = await Assert.That(counts[0]).IsEqualTo(100_000);
        _ = await Assert.That(counts.Skip(1).Sum()).IsEqualTo(0);
    }
}
