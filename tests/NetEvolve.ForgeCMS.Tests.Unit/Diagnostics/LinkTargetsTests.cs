namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using NetEvolve.ForgeCMS.Diagnostics;

public class LinkTargetsTests
{
    [Test]
    [Arguments("https://example.org/x")]
    [Arguments("HTTP://example.org")]
    [Arguments("mailto:someone@example.org")]
    [Arguments("tel:+100000")]
    [Arguments("ftp://example.org/file")]
    [Arguments("//cdn.example.org/a.js")]
    [Arguments("javascript:alert(1)")]
    public async Task ExternalTargets_AreClassifiedAndNeverInternal(string link)
    {
        var target = LinkTargets.Classify(link, "/posts/hello");

        _ = await Assert.That(target.Kind).IsEqualTo(LinkTargetKind.External);
        _ = await Assert.That(target.Path).IsNull();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("#section")]
    [Arguments("?page=2")]
    public async Task NothingToCheck_IsIgnored(string? link) =>
        await Assert.That(LinkTargets.Classify(link, "/a").Kind).IsEqualTo(LinkTargetKind.Ignore);

    [Test]
    [Arguments("/about", "/x", "/about")]
    [Arguments("/about/", "/x", "/about")]
    [Arguments("/about?x=1#top", "/x", "/about")]
    [Arguments("/", "/x", "/")]
    [Arguments("/a/./b", "/x", "/a/b")]
    [Arguments("/a/b/../c", "/x", "/a/c")]
    [Arguments("other", "/posts/hello", "/posts/other")]
    [Arguments("../about", "/posts/hello", "/about")]
    [Arguments("./pic.png", "/posts/hello", "/posts/pic.png")]
    [Arguments("pic.png", "/", "/pic.png")]
    [Arguments("/caf%C3%A9", "/x", "/café")]
    [Arguments("pic.png", "/docs/guide/", "/docs/guide/pic.png")]
    [Arguments("./pic.png", "/docs/guide/", "/docs/guide/pic.png")]
    [Arguments("../other", "/docs/guide/", "/docs/other")]
    [Arguments("sub/", "/docs/guide/", "/docs/guide/sub")]
    [Arguments("pic.png", "/docs/note", "/docs/pic.png")]
    [Arguments("../pic.png", "/docs/note", "/pic.png")]
    public async Task InternalTargets_AreNormalized(string link, string page, string expected)
    {
        var target = LinkTargets.Classify(link, page);

        _ = await Assert.That(target.Kind).IsEqualTo(LinkTargetKind.Internal);
        _ = await Assert.That(target.Path).IsEqualTo(expected);
    }

    [Test]
    [Arguments("/%2e%2e/etc/passwd")]
    [Arguments("/a/%2E%2E/b")]
    [Arguments("/a/%2e/b")]
    [Arguments("..%2fsecret")]
    [Arguments("/a%2fb")]
    [Arguments("/a%5cb")]
    [Arguments("/a\\b")]
    [Arguments("\\\\host\\share")]
    [Arguments("/../x")]
    [Arguments("../../../x")]
    [Arguments("/a//b")]
    [Arguments("/bad%zz")]
    [Arguments("/bad%4")]
    [Arguments("/bad%")]
    [Arguments("/%ff%fe")]
    [Arguments("/ctrl%00x")]
    [Arguments("/ctrl\u0001x")]
    [Arguments("/new\nline")]
    public async Task UnsafeTargets_AreInvalid_AndNeverFollowed(string link)
    {
        var target = LinkTargets.Classify(link, "/posts/hello");

        _ = await Assert.That(target.Kind).IsEqualTo(LinkTargetKind.Invalid);
        _ = await Assert.That(target.Path).IsNull();
    }

    [Test]
    public async Task VeryLongTargets_AreInvalid() =>
        await Assert
            .That(LinkTargets.Classify("/" + new string('a', LinkTargets.MaxLength), "/x").Kind)
            .IsEqualTo(LinkTargetKind.Invalid);

    [Test]
    public async Task RelativeTarget_OfAPageWithoutAddress_IsIgnored_ButAbsoluteIsChecked()
    {
        _ = await Assert.That(LinkTargets.Classify("other", null).Kind).IsEqualTo(LinkTargetKind.Ignore);
        _ = await Assert.That(LinkTargets.Classify("/other", null).Kind).IsEqualTo(LinkTargetKind.Internal);
    }
}
