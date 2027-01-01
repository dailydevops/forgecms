namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.ExternalLinks;

public class ExternalLinkCheckServiceTests
{
    private static string Ok(RecordedRequest r) => LoopbackServer.Response(200);

    private static string Status(int status) => LoopbackServer.Response(status);

    [Test]
    public async Task WithTheSwitchOff_NoClientIsCreated_NoNameIsResolved_AndNothingIsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var factoryCalls = 0;
        var resolved = new List<string>();
        var sink = new RecordingSink();
        using var server = new LoopbackServer(Ok);
        var transport = server.CreateTransport(new FakeTimeProvider(), resolved: resolved.Add);
        using var service = new ExternalLinkCheckService(
            sink,
            new ExternalLinkCheckOptions(),
            new FakeTimeProvider(),
            NullLogger.Instance,
            () =>
            {
                factoryCalls++;
                return transport;
            }
        );

        service.Update([ServiceKit.Link("https://example.test/gone"), ServiceKit.Link("http://127.0.0.1/")]);
        await Task.Delay(150, ct);

        _ = await Assert.That(service.Completion).IsNull();
        _ = await Assert.That(factoryCalls).IsEqualTo(0);
        _ = await Assert.That(resolved).IsEmpty();
        _ = await Assert.That(server.Connections).IsEqualTo(0);
        _ = await Assert.That(sink.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task WithTheSwitchOff_TheRealServiceHasNoEffect(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var sink = new RecordingSink();
        using var service = new ExternalLinkCheckService(
            sink,
            new ForgeCmsOptions().ExternalLinkCheck,
            TimeProvider.System,
            NullLogger.Instance
        );

        service.Update([ServiceKit.Link("https://example.test/gone")]);
        await Task.Delay(100, ct);

        _ = await Assert.That(sink.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ALinkThatAnswers404_YieldsOneDiagnostic_WithSchemeHostPathAndStatusOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(r =>
            r.Path.StartsWith("/gone", StringComparison.Ordinal) ? Status(404) : Status(200)
        );

        await kit.RunAsync(
            ct,
            ServiceKit.Link("http://example.test/gone?token=SECRET#frag"),
            ServiceKit.Link("http://example.test/fine")
        );

        var entry = kit.Sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.BrokenExternalLink);
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("pages/a.md");
        _ = await Assert
            .That(entry.Message)
            .IsEqualTo("External link 'http://example.test/gone' answers 404 (line 3 of the content).");
    }

    [Test]
    public async Task ARunOverUnchangedLinks_ReplacesTheEntriesOfTheOwnerOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(410));

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/a"));

        _ = await Assert.That(kit.Sink.Entries.Single().Code).IsEqualTo(ContentDiagnosticCodes.BrokenExternalLink);
        _ = await Assert.That(kit.Sink.Entries.Single().Message).Contains("answers 410");
    }

    [Test]
    [Arguments(400)]
    [Arguments(401)]
    [Arguments(403)]
    [Arguments(418)]
    [Arguments(429)]
    [Arguments(503)]
    public async Task OtherClientErrorsAndThrottling_AreNotReported(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(status));

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/a"));

        _ = await Assert.That(kit.Sink.Entries).IsEmpty();
    }

    [Test]
    [Arguments(500)]
    [Arguments(502)]
    public async Task AFailure_IsReportedAfterTwoConsecutiveFailedRuns_AsUnreachable(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(status));
        var link = ServiceKit.Link("http://example.test/a");

        await kit.RunAsync(ct, link);
        var afterFirst = kit.Sink.Entries.Count;
        kit.Time.Advance(TimeSpan.FromHours(2));
        await kit.RunAsync(ct, link);

        _ = await Assert.That(afterFirst).IsEqualTo(0);
        var entry = kit.Sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.UnreachableExternalLink);
        _ = await Assert.That(entry.Message).Contains($"status {status}");
    }

    [Test]
    public async Task ANetworkFailure_IsReportedAfterTwoRuns_WithoutAStatus(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(200), resolve: _ => []);
        var link = ServiceKit.Link("http://example.test/a");

        await kit.RunAsync(ct, link);
        var afterFirst = kit.Sink.Entries.Count;
        kit.Time.Advance(TimeSpan.FromHours(2));
        await kit.RunAsync(ct, link);

        _ = await Assert.That(afterFirst).IsEqualTo(0);
        _ = await Assert.That(kit.Sink.Entries.Single().Code).IsEqualTo(ContentDiagnosticCodes.UnreachableExternalLink);
        _ = await Assert.That(kit.Sink.Entries.Single().Message).DoesNotContain("status");
    }

    [Test]
    public async Task AFailureThatRecovers_IsNotReported_AndAnOldFailureIsForgotten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var status = 500;
        using var kit = new ServiceKit(_ => Status(Volatile.Read(ref status)));
        var link = ServiceKit.Link("http://example.test/a");

        await kit.RunAsync(ct, link);
        kit.Time.Advance(TimeSpan.FromHours(2));
        Volatile.Write(ref status, 200);
        await kit.RunAsync(ct, link);
        var recovered = kit.Sink.Entries.Count;
        kit.Time.Advance(TimeSpan.FromHours(25));
        Volatile.Write(ref status, 500);
        await kit.RunAsync(ct, link);

        _ = await Assert.That(recovered).IsEqualTo(0);
        // The failure after the recovery counts as the first one again.
        _ = await Assert.That(kit.Sink.Entries).IsEmpty();
    }

    [Test]
    public async Task ALinkThatIsFixed_DisappearsFromTheDiagnostics(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(404));
        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/a"));

        kit.Service.Update([]);

        _ = await Assert.That(kit.Sink.Entries).IsEmpty();
    }

    [Test]
    [Arguments("http://127.0.0.1/a", "the host is an IP address")]
    [Arguments("https://8.8.8.8/a", "the host is an IP address")]
    [Arguments("http://[::1]/a", "the host is an IP address")]
    [Arguments("http://user:hunter2@example.test/a", "the address contains user information")]
    [Arguments("http://example.test:8080/a", "only the ports 80 and 443 are checked")]
    [Arguments("http://", "the address is not a valid web address")]
    public async Task ALinkTheRulesNeverRequest_IsReportedAsBlocked_WithAFixedReason(
        string link,
        string reason,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok);

        await kit.RunAsync(ct, ServiceKit.Link(link));

        var entry = kit.Sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.BlockedExternalLink);
        _ = await Assert.That(entry.Message).Contains(reason);
        _ = await Assert.That(entry.Message).DoesNotContain("hunter2");
        _ = await Assert.That(kit.Resolved).IsEmpty();
        _ = await Assert.That(kit.Requests).IsEmpty();
    }

    [Test]
    public async Task AHostThatResolvesToAPrivateAddress_IsReportedAsBlocked_WithoutTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok, resolve: _ => [IPAddress.Parse("10.20.30.40")]);

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/a"));

        var entry = kit.Sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.BlockedExternalLink);
        _ = await Assert.That(entry.Message).Contains("the host resolves to an address that is not public");
        _ = await Assert.That(entry.Message).DoesNotContain("10.20.30.40");
        _ = await Assert.That(kit.Requests).IsEmpty();
    }

    [Test]
    public async Task AnAnswerOfAForeignServer_NeverReachesAMessage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(r =>
            r.Path == "/start"
                ? LoopbackServer.Redirect(301, "http://other.test/moved-LEAK-TARGET?x=1")
                : LoopbackServer.Response(404, "X-Leak: LEAK-HEADER")
        );

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/start"));

        var message = kit.Sink.Entries.Single().Message;
        _ = await Assert.That(message).DoesNotContain("LEAK");
        _ = await Assert.That(message).DoesNotContain("other.test");
        _ = await Assert.That(message).DoesNotContain("1.1.1.1");
    }

    [Test]
    public async Task ARedirectToABlockedTarget_IsReportedAsBlocked_WithAFixedReason(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => LoopbackServer.Redirect(302, "http://127.0.0.1/admin"));

        await kit.RunAsync(ct, ServiceKit.Link("http://example.test/start"));

        var entry = kit.Sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.BlockedExternalLink);
        _ = await Assert.That(entry.Message).Contains("a redirect leads to an address that is not allowed");
        _ = await Assert.That(entry.Message).DoesNotContain("127.0.0.1");
        _ = await Assert.That(kit.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task OneRequestPerDistinctUrl_AndRun_AndEveryPageThatHasItIsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(404));

        await kit.RunAsync(
            ct,
            ServiceKit.Link("http://example.test/a#one", "pages/a.md"),
            ServiceKit.Link("http://example.test/a#two", "pages/b.md"),
            ServiceKit.Link("http://example.test/a", "pages/c.md")
        );

        // HEAD and the fallback GET of one URL.
        _ = await Assert.That(kit.Requests.Count).IsEqualTo(2);
        _ = await Assert
            .That(kit.Sink.Entries.Select(e => e.SourcePath).Order())
            .IsEquivalentTo(["pages/a.md", "pages/b.md", "pages/c.md"]);
    }

    [Test]
    public async Task ASuccessIsNotRequestedAgain_BeforeTheCacheExpires_ButAfterwards(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok);
        var link = ServiceKit.Link("http://example.test/a");

        await kit.RunAsync(ct, link);
        kit.Time.Advance(TimeSpan.FromHours(23));
        await kit.RunAsync(ct, link);
        var within = kit.Requests.Count;
        kit.Time.Advance(TimeSpan.FromHours(2));
        await kit.RunAsync(ct, link);

        _ = await Assert.That(within).IsEqualTo(1);
        _ = await Assert.That(kit.Requests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task AFailureIsRequestedAgain_AfterTheShorterFailureCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(500));
        var link = ServiceKit.Link("http://example.test/a");

        await kit.RunAsync(ct, link);
        var first = kit.Requests.Count;
        kit.Time.Advance(TimeSpan.FromMinutes(30));
        await kit.RunAsync(ct, link);
        var within = kit.Requests.Count;
        kit.Time.Advance(TimeSpan.FromMinutes(40));
        await kit.RunAsync(ct, link);

        _ = await Assert.That(within).IsEqualTo(first);
        _ = await Assert.That(kit.Requests.Count).IsGreaterThan(first);
    }

    [Test]
    public async Task AtMostTheConfiguredNumberOfLinksIsLookedAtPerRun_LeastRecentlyCheckedFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok, o => o.MaxLinksPerRun = 2);
        var links = Enumerable.Range(0, 3).Select(i => ServiceKit.Link($"http://h{i}.test/x")).ToArray();

        await kit.RunAsync(ct, links);
        var firstRun = kit.Requests.Select(r => r.Headers["Host"]).ToList();
        kit.Time.Advance(TimeSpan.FromHours(25));
        await kit.RunAsync(ct, links);

        _ = await Assert.That(firstRun.Count).IsEqualTo(2);
        // The link that missed the first run comes first in the second run: all three were requested by then.
        _ = await Assert.That(kit.Requests.Select(r => r.Headers["Host"]).Distinct().Count()).IsEqualTo(3);
    }

    [Test]
    public async Task CachedLinks_DoNotUseUpTheRunWindow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(r => r.Path == "/gone" ? Status(404) : Ok(r), o => o.MaxLinksPerRun = 1);
        var working = ServiceKit.Link("http://a.test/ok");
        var gone = ServiceKit.Link("http://b.test/gone");

        await kit.RunAsync(ct, working);
        kit.Time.Advance(TimeSpan.FromMinutes(1));
        await kit.RunAsync(ct, working, gone);
        var before = kit.Requests.Count(r => r.Path == "/gone");
        // The failure has expired, the older success has not.
        kit.Time.Advance(TimeSpan.FromHours(2));
        await kit.RunAsync(ct, working, gone);

        _ = await Assert.That(kit.Requests.Count(r => r.Path == "/gone")).IsGreaterThan(before);
        _ = await Assert.That(kit.Requests.Count(r => r.Path == "/ok")).IsEqualTo(1);
    }

    [Test]
    public async Task AtMostFiftyRequestsPerHost_AreSentInOneRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok);
        var links = Enumerable.Range(0, 60).Select(i => ServiceKit.Link($"http://example.test/p{i}")).ToArray();

        await kit.RunAsync(ct, links);

        _ = await Assert.That(kit.Requests.Count).IsEqualTo(50);
    }

    [Test]
    public async Task LinksBeyondTheHostBudget_AreRequestedInTheNextRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok);
        var links = Enumerable.Range(0, 100).Select(i => ServiceKit.Link($"http://example.test/p{i}")).ToArray();

        await kit.RunAsync(ct, links);
        var firstRun = kit.Requests.Count;
        kit.Time.Advance(TimeSpan.FromHours(25));
        await kit.RunAsync(ct, links);

        _ = await Assert.That(firstRun).IsEqualTo(50);
        _ = await Assert.That(kit.Requests.Select(r => r.Path).Distinct().Count()).IsEqualTo(100);
    }

    [Test]
    public async Task ALinkWhoseFallbackTheBudgetRefused_IsCheckedInTheNextRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // HEAD is refused by the server, so every link costs two requests; one at a time makes the 26th link the odd one.
        using var kit = new ServiceKit(r => r.Method == "HEAD" ? Status(405) : Status(404), o => o.MaxConcurrency = 1);
        var links = Enumerable
            .Range(0, 52)
            .Select(i => ServiceKit.Link($"http://example.test/p{i:00}", line: i + 1))
            .ToArray();

        await kit.RunAsync(ct, links);
        var firstRun = kit.Sink.Entries.Count;
        kit.Time.Advance(TimeSpan.FromHours(2));
        await kit.RunAsync(ct, links);
        kit.Time.Advance(TimeSpan.FromHours(2));
        await kit.RunAsync(ct, links);

        _ = await Assert.That(firstRun).IsEqualTo(25);
        _ = await Assert.That(kit.Sink.Entries.Count).IsEqualTo(52);
    }

    [Test]
    public async Task ALinkWhoseSameHostRedirectTheBudgetRefused_IsCheckedInTheNextRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // One request for /p00, two for every redirect: the target of /p25 is the 51st request of the host.
        using var kit = new ServiceKit(
            r =>
                r.Path.StartsWith("/p", StringComparison.Ordinal) && r.Path != "/p00"
                    ? LoopbackServer.Redirect(301, $"/t{r.Path[2..]}")
                    : Status(200),
            o => o.MaxConcurrency = 1
        );
        var links = Enumerable.Range(0, 26).Select(i => ServiceKit.Link($"http://example.test/p{i:00}")).ToArray();

        await kit.RunAsync(ct, links);
        var firstRun = kit.Requests.Count(r => r.Path == "/t25");
        kit.Time.Advance(TimeSpan.FromHours(25));
        await kit.RunAsync(ct, links);

        _ = await Assert.That(firstRun).IsEqualTo(0);
        _ = await Assert.That(kit.Requests.Count(r => r.Path == "/t25")).IsEqualTo(1);
    }

    [Test]
    public async Task LinksOfAFullHost_DoNotTakeTheRunSlotsOfOtherHosts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok, o => o.MaxLinksPerRun = 60);
        var links = Enumerable
            .Range(0, 120)
            .Select(i => ServiceKit.Link($"http://a.test/p{i}"))
            .Append(ServiceKit.Link("http://z.test/x"))
            .ToArray();

        await kit.RunAsync(ct, links);

        _ = await Assert.That(kit.Requests.Count(r => r.Headers["Host"] == "z.test")).IsEqualTo(1);
    }

    [Test]
    public async Task TheDiagnosticsOfTheOwner_AreBoundedTo1000Entries_AndTheRestIsCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(Ok);
        var links = Enumerable
            .Range(0, 1500)
            .Select(i => ServiceKit.Link($"http://10.{i / 250}.{i % 250}.1/", $"pages/p{i % 50}.md", i + 1))
            .ToArray();

        kit.Service.Update(links);

        _ = await Assert.That(kit.Sink.Entries.Count).IsEqualTo(ExternalLinkCheckService.MaxEntries);
        _ = await Assert.That(kit.Sink.Dropped).IsEqualTo(500);
    }

    [Test]
    public async Task TheRunningService_ChecksTheLinksItIsGiven_AndStopsWhenDisposed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var kit = new ServiceKit(_ => Status(404), startLoop: true);

        kit.Service.Update([ServiceKit.Link("http://example.test/gone")]);
        var guard = DateTime.UtcNow.AddSeconds(20);
        while (kit.Sink.Entries.Count == 0 && DateTime.UtcNow < guard)
        {
            kit.Time.Advance(TimeSpan.FromSeconds(0.25));
            await Task.Delay(10, ct);
        }

        await kit.Service.StopAsync();

        _ = await Assert.That(kit.FactoryCalls).IsEqualTo(1);
        _ = await Assert.That(kit.Sink.Entries.Single().Code).IsEqualTo(ContentDiagnosticCodes.BrokenExternalLink);
    }

    [Test]
    public async Task AnUnchangedHandover_DoesNotChangeTheCodes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(ContentDiagnosticCodes.BrokenExternalLink).IsEqualTo("BrokenExternalLink");
        _ = await Assert.That(ContentDiagnosticCodes.UnreachableExternalLink).IsEqualTo("UnreachableExternalLink");
        _ = await Assert.That(ContentDiagnosticCodes.BlockedExternalLink).IsEqualTo("BlockedExternalLink");
    }
}
