namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Net;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>The named values of the external link codes (WP-131b).</summary>
public class ExternalLinkArgumentsTests
{
    private static string Status(int status) => LoopbackServer.Response(status);

    [Test]
    public async Task Broken_CarriesLinkStatusAndLine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(404));

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/gone?token=SECRET#frag", line: 7));

        var values = kit.Sink.Entries.Single().Arguments.Values;
        _ = await Assert.That(values["link"]).IsEqualTo("http://example.test/gone");
        _ = await Assert.That(values["status"]).IsEqualTo("404");
        _ = await Assert.That(values["line"]).IsEqualTo("7");
        _ = await Assert.That(values.Values.Any(v => v.Contains("SECRET", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Unreachable_WithAStatus_HasKindStatus_AndWithoutOneKindPlain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var withStatus = new ServiceKit(_ => Status(500));
        using var plain = new ServiceKit(_ => Status(200), resolve: _ => []);
        var link = ServiceKit.Link("http://example.test/a");

        foreach (var kit in new[] { withStatus, plain })
        {
            await kit.RunAsync(ct, link);
            kit.Time.Advance(TimeSpan.FromHours(2));
            await kit.RunAsync(ct, link);
        }

        var one = withStatus.Sink.Entries.Single().Arguments.Values;
        var two = plain.Sink.Entries.Single().Arguments.Values;
        _ = await Assert.That(one["kind"]).IsEqualTo("status");
        _ = await Assert.That(one["status"]).IsEqualTo("500");
        _ = await Assert.That(two["kind"]).IsEqualTo("plain");
        _ = await Assert.That(two.ContainsKey("status")).IsFalse();
        _ = await Assert.That(two["link"]).IsEqualTo("http://example.test/a");
    }

    [Test]
    [Arguments("http://127.0.0.1/a", "ipLiteral")]
    [Arguments("http://user:hunter2@example.test/a", "userInfo")]
    [Arguments("http://example.test:8080/a", "port")]
    [Arguments("http://", "invalid")]
    public async Task Blocked_CarriesAReasonKey_AndNeverTheSecret(string link, string reason, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(200));

        await kit.RunAsync(ct, ServiceKit.Link(link));

        var entry = kit.Sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.BlockedExternalLink);
        _ = await Assert.That(entry.Arguments.Values["reason"]).IsEqualTo(reason);
        _ = await Assert
            .That(entry.Arguments.Values.Values.Any(v => v.Contains("hunter2", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task Blocked_ForAPrivateAddress_HasReasonAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(200), resolve: _ => [IPAddress.Parse("10.20.30.40")]);

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/a"));

        var values = kit.Sink.Entries.Single().Arguments.Values;
        _ = await Assert.That(values["reason"]).IsEqualTo("address");
        _ = await Assert.That(values.Values.Any(v => v.Contains("10.20.30.40", StringComparison.Ordinal))).IsFalse();
    }
}
