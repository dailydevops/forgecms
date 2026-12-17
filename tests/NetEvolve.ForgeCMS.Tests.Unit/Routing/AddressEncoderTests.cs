namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using Microsoft.AspNetCore.Http;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Routing;

public class AddressEncoderTests
{
    private static readonly string[] Multi = ["1", "<2>"];

    [Test]
    [Arguments("/", "/")]
    [Arguments("/a/b", "/a/b")]
    [Arguments("/a b/c?d", "/a%20b/c%3Fd")]
    [Arguments("/a:b/%41", "/a%3Ab/%2541")]
    [Arguments("/caf\u00e9", "/caf%C3%A9")]
    public async Task Path_EncodesEverySegment(string path, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);

        _ = await Assert.That(AddressEncoder.Path(path)).IsEqualTo(expected);
    }

    [Test]
    public async Task Query_ReEncodesAndCanDropOneParameter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var query = new QueryCollection(
            new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
            {
                ["a"] = "x y",
                ["Page"] = "1",
                ["b"] = Multi,
            }
        );

        _ = await Assert.That(AddressEncoder.Query(query)).IsEqualTo("?a=x%20y&Page=1&b=1&b=%3C2%3E");
        _ = await Assert.That(AddressEncoder.Query(query, "page")).IsEqualTo("?a=x%20y&b=1&b=%3C2%3E");
        _ = await Assert.That(AddressEncoder.Query(QueryCollection.Empty)).IsEmpty();
    }

    [Test]
    [Arguments(PagingStyle.Path, "/posts", 1, "/posts")]
    [Arguments(PagingStyle.Path, "/posts", 3, "/posts/page/3")]
    [Arguments(PagingStyle.Path, "/", 2, "/page/2")]
    [Arguments(PagingStyle.Query, "/posts", 2, "/posts?page=2")]
    [Arguments(PagingStyle.Query, "/", 2, "/?page=2")]
    [Arguments(PagingStyle.Query, "/posts", 1, "/posts")]
    public async Task PagingAddresses_FollowTheStyle(
        PagingStyle style,
        string address,
        int page,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(address);

        _ = await Assert.That(PagingAddresses.Page(style, "page", address, page)).IsEqualTo(expected);
    }
}
