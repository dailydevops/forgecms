namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using NetEvolve.ForgeCMS.Search;

public class SearchAddressesTests
{
    [Test]
    [Arguments("/search")]
    [Arguments("/find/it")]
    [Arguments("/s-e_a.rch2")]
    public async Task ValidAddress_HasNoReason(string address) =>
        _ = await Assert.That(SearchAddresses.Validate(address)).IsNull();

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("search")]
    [Arguments("/")]
    [Arguments("/search/")]
    [Arguments("/a//b")]
    [Arguments("/.a")]
    [Arguments("/A")]
    [Arguments("/a b")]
    [Arguments("/a?b")]
    [Arguments("/a#b")]
    [Arguments("/ä")]
    public async Task InvalidAddress_HasAReason(string? address) =>
        _ = await Assert.That(SearchAddresses.Validate(address)).IsNotNull();

    [Test]
    public async Task TooLongAddress_HasAReason() =>
        _ = await Assert.That(SearchAddresses.Validate("/" + new string('a', 200))).IsNotNull();
}
