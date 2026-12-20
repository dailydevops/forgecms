namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

/// <summary>A slow machine must not make the fake clock fire the production time limits (WP-203l).</summary>
public class ServiceKitStallTests
{
    [Test]
    public async Task ARealStallBeforeTheResponse_DoesNotFireTheTimeLimits(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ =>
        {
            Thread.Sleep(600);
            return LoopbackServer.Response(404);
        });

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/gone", line: 7));

        var values = kit.Sink.Entries.Single().Arguments.Values;
        _ = await Assert.That(values["status"]).IsEqualTo("404");
    }
}
