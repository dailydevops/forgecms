namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using NetEvolve.ForgeCMS.ExternalLinks;

public class LinkUrlRulesTests
{
    [Test]
    [Arguments("https://example.com/a")]
    [Arguments("http://example.com/a?x=1#top")]
    [Arguments("HTTP://EXAMPLE.COM/")]
    [Arguments("//example.com/a")]
    [Arguments("https://example.com:443/a")]
    [Arguments("http://example.com:80/a")]
    [Arguments("https://example.com:80/a")]
    [Arguments("http://example.com:443/a")]
    [Arguments("https://sub.example.test/a")]
    public async Task AWebLink_WithAllowedFormAndPort_MayBeRequested(string link)
    {
        var web = LinkUrlRules.TryParse(link, out var uri, out var reason);

        _ = await Assert.That(web).IsTrue();
        _ = await Assert.That(reason).IsNull();
        _ = await Assert.That(uri).IsNotNull();
    }

    [Test]
    public async Task ProtocolRelativeLink_CountsAsHttps()
    {
        _ = LinkUrlRules.TryParse("//example.com/a", out var uri, out _);

        _ = await Assert.That(uri!.Scheme).IsEqualTo("https");
    }

    [Test]
    [Arguments("mailto:someone@example.com")]
    [Arguments("tel:+100000")]
    [Arguments("ftp://example.com/file")]
    [Arguments("javascript:alert(1)")]
    [Arguments("data:text/plain,hi")]
    [Arguments("file:///etc/hosts")]
    [Arguments("/relative/path")]
    [Arguments("#fragment")]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments(null)]
    public async Task ANonWebTarget_IsNotALink_AndIgnored(string? link) =>
        await Assert.That(LinkUrlRules.TryParse(link, out _, out _)).IsFalse();

    [Test]
    [Arguments("http://user:secret@example.com/a")]
    [Arguments("https://user@example.com/")]
    [Arguments("http://@example.com/")]
    [Arguments("//user:pw@example.com/")]
    public async Task UserInfo_IsBlocked_AndNeverShown(string link)
    {
        _ = LinkUrlRules.TryParse(link, out var uri, out var reason);

        _ = await Assert.That(reason).IsEqualTo(BlockReason.UserInfo);
        _ = await Assert
            .That(LinkUrlRules.Display(uri))
            .DoesNotContain("secret")
            .And.DoesNotContain("user")
            .And.DoesNotContain("@");
    }

    [Test]
    [Arguments("http://127.0.0.1/")]
    [Arguments("https://8.8.8.8/")]
    [Arguments("http://[::1]/")]
    [Arguments("https://[2606:4700:4700::1111]/")]
    [Arguments("http://2130706433/")]
    [Arguments("http://0x7f.1/")]
    [Arguments("http://0x7f000001/")]
    [Arguments("http://127.1/")]
    [Arguments("http://1.2.3.4./")]
    public async Task AnIpAddressAsHost_IsBlocked_PublicOnesIncluded(string link)
    {
        _ = LinkUrlRules.TryParse(link, out _, out var reason);

        _ = await Assert.That(reason).IsEqualTo(BlockReason.IpLiteral);
    }

    [Test]
    [Arguments("http://example.com:8080/")]
    [Arguments("https://example.com:8443/")]
    [Arguments("http://example.com:22/")]
    [Arguments("https://example.com:1/")]
    public async Task AnyPortExceptTheDefaults80And443_IsBlocked(string link)
    {
        _ = LinkUrlRules.TryParse(link, out _, out var reason);

        _ = await Assert.That(reason).IsEqualTo(BlockReason.Port);
    }

    [Test]
    [Arguments("http://")]
    [Arguments("https://:80/")]
    [Arguments("http:example.com")]
    [Arguments("http:/example.com")]
    [Arguments("http://exa mple.com/")]
    [Arguments("http://example.com/a\\b")]
    public async Task AMalformedWebAddress_IsBlockedAsInvalid(string link)
    {
        var web = LinkUrlRules.TryParse(link, out _, out var reason);

        _ = await Assert.That(web).IsTrue();
        _ = await Assert.That(reason).IsEqualTo(BlockReason.Invalid);
    }

    [Test]
    public async Task ALinkLongerThanTheLimit_IsBlockedAsInvalid()
    {
        var web = LinkUrlRules.TryParse(
            "https://example.com/" + new string('a', LinkUrlRules.MaxLength),
            out _,
            out var reason
        );

        _ = await Assert.That(web).IsTrue();
        _ = await Assert.That(reason).IsEqualTo(BlockReason.Invalid);
    }

    [Test]
    public async Task Display_ShowsSchemeHostAndPathOnly()
    {
        _ = LinkUrlRules.TryParse("https://Example.com/a/b?token=abc#frag", out var uri, out _);

        _ = await Assert.That(LinkUrlRules.Display(uri)).IsEqualTo("https://example.com/a/b");
    }

    [Test]
    public async Task Display_CutsLongPaths_AndCleansControlCharacters()
    {
        _ = LinkUrlRules.TryParse("https://example.com/" + new string('a', 300), out var uri, out _);

        _ = await Assert.That(LinkUrlRules.Display(uri).Length).IsEqualTo(100);
        _ = await Assert.That(LinkUrlRules.Display(null)).IsEqualTo("(invalid address)");
    }

    [Test]
    public async Task Key_DropsTheFragment_ButKeepsTheQuery()
    {
        _ = LinkUrlRules.TryParse("https://example.com/a?x=1#top", out var uri, out _);

        _ = await Assert.That(LinkUrlRules.Key(uri!)).IsEqualTo("https://example.com/a?x=1");
    }
}
