namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class AuthorContractTests
{
    private static readonly Uri Page = new("/authors/jane", UriKind.Relative);

    [Test]
    [Arguments("http://example.test/a")]
    [Arguments("https://example.test/a")]
    public async Task AuthorLink_AllowedSchemes_Accepted(string address) =>
        _ = await Assert.That(new AuthorLink("Link", new Uri(address)).Url.OriginalString).IsEqualTo(address);

    [Test]
    [Arguments("mailto:jane@example.test")]
    [Arguments("mailto:jane@example.test?bcc=other@example.test")]
    [Arguments("mailto:jane@example.test?subject=a%0D%0ABcc:other")]
    [Arguments("javascript:alert(1)")]
    [Arguments("data:text/html,x")]
    [Arguments("ftp://example.test/a")]
    [Arguments("file:///etc/passwd")]
    [Arguments("/relative")]
    public async Task AuthorLink_OtherAddresses_Rejected(string address)
    {
        _ = Assert.Throws<ArgumentException>(() =>
            _ = new AuthorLink("Link", new Uri(address, UriKind.RelativeOrAbsolute))
        );
        var link = new AuthorLink("Link", new Uri("https://example.test"));
        _ = Assert.Throws<ArgumentException>(() =>
            _ = link with { Url = new Uri(address, UriKind.RelativeOrAbsolute) }
        );
        _ = await Assert.That(link.Title).IsEqualTo("Link");
    }

    [Test]
    public async Task AuthorProfile_Defaults()
    {
        var profile = new AuthorProfile("Jane", Page);

        _ = await Assert.That(profile.Bio).IsNull();
        _ = await Assert.That(profile.Avatar).IsNull();
        _ = await Assert.That(profile.Links).IsEmpty();
    }

    [Test]
    public async Task AuthorProfile_SiteRelativeAvatar_Accepted() =>
        _ = await Assert
            .That(
                new AuthorProfile("Jane", Page, "Bio", new Uri("/assets/jane.png", UriKind.Relative))
                    .Avatar!
                    .OriginalString
            )
            .IsEqualTo("/assets/jane.png");

    [Test]
    [Arguments("https://cdn.example.test/jane.png")]
    [Arguments("//cdn.example.test/jane.png")]
    [Arguments("assets/jane.png")]
    [Arguments("/assets\\jane.png")]
    [Arguments("/assets//jane.png")]
    [Arguments("data:image/png;base64,AAAA")]
    public async Task AuthorProfile_OtherAvatar_Rejected(string avatar)
    {
        var uri = new Uri(avatar, UriKind.RelativeOrAbsolute);
        _ = Assert.Throws<ArgumentException>(() => _ = new AuthorProfile("Jane", Page, null, uri));
        _ = Assert.Throws<ArgumentException>(() => _ = new AuthorProfile("Jane", Page) with { Avatar = uri });
        _ = await Assert.That(uri).IsNotNull();
    }

    [Test]
    public async Task AuthorProfile_ControlCharacterInAvatar_Rejected()
    {
        _ = Assert.Throws<ArgumentException>(() =>
            _ = new AuthorProfile("Jane", Page, null, new Uri("/a\nb.png", UriKind.Relative))
        );
        await Task.CompletedTask;
    }
}
