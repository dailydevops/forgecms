namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Net;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.ExternalLinks;
using NetEvolve.ForgeCMS.Tests.Unit.Search;

public class LinkProbeTests
{
    private static Uri Link(string url) => new(url);

    private static RetryClock NewClock() => new(new DateTimeOffset(2027, 5, 1, 8, 0, 0, TimeSpan.Zero));

    // Waits for the event a test expects, or for the probe to end without it, so that the assertions that follow fail.
    private static async Task EventOrEndAsync(Task probe, Task expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Task.WhenAny(probe, expected).WaitAsync(Hang.Guard, ct);
    }

    [Test]
    public async Task ASuccessfulHead_IsOk_AfterOneRequest_WithTheFixedHeaders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a?x=1"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
        var request = server.Requests.Single();
        _ = await Assert.That(request.Method).IsEqualTo("HEAD");
        _ = await Assert.That(request.Path).IsEqualTo("/a?x=1");
        _ = await Assert.That(request.Headers["User-Agent"]).IsEqualTo(LinkTransport.UserAgent);
        _ = await Assert.That(request.Headers["Accept"]).IsEqualTo("*/*");
        _ = await Assert.That(request.Headers.ContainsKey("Range")).IsFalse();
    }

    [Test]
    public async Task TheUserAgent_IsTheDecidedText(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(LinkTransport.UserAgent)
            .IsEqualTo("ForgeCMS-LinkCheck/1.0 (+https://github.com/dailydevops/forgecms)");
    }

    [Test]
    public async Task NoRequest_SendsCookies_Credentials_Referer_OrEncodings(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Method == "HEAD" ? LoopbackServer.Response(405) : LoopbackServer.Response(200, "Set-Cookie: a=b")
        );

        _ = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(server.Requests.Count).IsEqualTo(2);
        foreach (var request in server.Requests)
        {
            foreach (
                var name in new[] { "Cookie", "Authorization", "Proxy-Authorization", "Referer", "Accept-Encoding" }
            )
            {
                _ = await Assert.That(request.Headers.ContainsKey(name)).IsFalse();
            }
        }
    }

    [Test]
    public async Task WhenHeadIsRefused_OneGetForOneByteDecides(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Method == "HEAD" ? LoopbackServer.Response(405) : LoopbackServer.Response(206)
        );

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
        var requests = server.Requests.ToArray();
        _ = await Assert.That(requests.Select(r => r.Method)).IsEquivalentTo(["HEAD", "GET"]);
        _ = await Assert.That(requests[1].Headers["Range"]).IsEqualTo("bytes=0-0");
    }

    [Test]
    [Arguments(404)]
    [Arguments(410)]
    public async Task NotFoundAndGone_AreBroken_AtOnce(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(status));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Broken);
        _ = await Assert.That(result.Status).IsEqualTo(status);
        _ = await Assert.That(server.Requests.Select(r => r.Method)).IsEquivalentTo(["HEAD", "GET"]);
    }

    [Test]
    public async Task AGetThatSucceeds_AfterAHeadThatSaysNotFound_IsOk(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Method == "HEAD" ? LoopbackServer.Response(404) : LoopbackServer.Response(200)
        );

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
    }

    [Test]
    [Arguments(500)]
    [Arguments(501)]
    [Arguments(502)]
    [Arguments(504)]
    public async Task ServerErrors_ExceptTheThrottlingOnes_Fail(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(status));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Failed);
        _ = await Assert.That(result.Status).IsEqualTo(status);
    }

    [Test]
    [Arguments(400)]
    [Arguments(401)]
    [Arguments(403)]
    [Arguments(406)]
    [Arguments(418)]
    [Arguments(451)]
    public async Task OtherClientErrors_AreInconclusive_AndNotReported(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(status));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Inconclusive);
    }

    [Test]
    [Arguments(429)]
    [Arguments(503)]
    public async Task Throttling_IsInconclusive_AndTheHostIsSkippedWithoutRetryAfter(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(status));
        var time = new FakeTimeProvider();
        var probe = server.CreateProbe(time);

        var first = await probe.CheckAsync(Link("http://example.test/a"), ct);
        var second = await probe.CheckAsync(Link("http://example.test/b"), ct);

        _ = await Assert.That(first.Kind).IsEqualTo(ProbeKind.Inconclusive);
        _ = await Assert.That(second.Kind).IsEqualTo(ProbeKind.Inconclusive);
        // The first answer was the only request: no GET after a throttled HEAD and nothing for the second link.
        _ = await Assert.That(server.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Throttling_WithRetryAfterWithinAMinute_DelaysTheNextRequestToTheHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var calls = 0;
        using var server = new LoopbackServer(_ =>
            Interlocked.Increment(ref calls) == 1
                ? LoopbackServer.Response(429, "Retry-After: 30")
                : LoopbackServer.Response(200)
        );
        var time = NewClock();
        var probe = server.CreateProbe(time);

        var first = await probe.CheckAsync(Link("http://example.test/a"), ct);
        var second = probe.CheckAsync(Link("http://example.test/b"), ct);
        await EventOrEndAsync(second, time.WaitForTimerAsync(TimeSpan.FromSeconds(30), ct), ct);
        var waitingBefore = second.IsCompleted;
        _ = await Assert.That(server.Requests.Count).IsEqualTo(1);
        time.Advance(TimeSpan.FromSeconds(31));
        var result = await second;

        _ = await Assert.That(first.Kind).IsEqualTo(ProbeKind.Inconclusive);
        _ = await Assert.That(waitingBefore).IsFalse();
        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
    }

    [Test]
    [Arguments(301)]
    [Arguments(302)]
    [Arguments(303)]
    [Arguments(307)]
    [Arguments(308)]
    public async Task ARedirect_IsFollowedByHand_WithAFreshHeadForEveryHop(int status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Path == "/start" ? LoopbackServer.Redirect(status, "/final") : LoopbackServer.Response(200)
        );

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/start"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
        _ = await Assert
            .That(server.Requests.Select(r => $"{r.Method} {r.Path}"))
            .IsEquivalentTo(["HEAD /start", "HEAD /final"]);
    }

    [Test]
    public async Task AFinalAnswerOf404_AfterARedirect_IsBroken(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Path == "/start" ? LoopbackServer.Redirect(301, "http://other.test/moved") : LoopbackServer.Response(404)
        );

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/start"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Broken);
    }

    private static string Chain(RecordedRequest r, int lastRedirecting)
    {
        var n = int.Parse(r.Path[2..], System.Globalization.CultureInfo.InvariantCulture);
        return n < lastRedirecting ? LoopbackServer.Redirect(302, $"/r{n + 1}") : LoopbackServer.Response(200);
    }

    [Test]
    public async Task FiveRedirects_AreFollowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r => Chain(r, 5));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/r0"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
        _ = await Assert.That(server.Requests.Count).IsEqualTo(6);
    }

    [Test]
    public async Task ASixthRedirect_Fails_AndIsNotFollowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r => Chain(r, 6));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/r0"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Failed);
        _ = await Assert.That(server.Requests.Count).IsEqualTo(6);
    }

    [Test]
    public async Task ARedirectLoop_IsDetected_AndFails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r => LoopbackServer.Redirect(302, r.Path == "/a" ? "/b" : "/a"));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Failed);
        _ = await Assert.That(server.Requests.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments("http://127.0.0.1/x", "Redirect")]
    [Arguments("http://8.8.8.8/x", "Redirect")]
    [Arguments("http://[::1]/x", "Redirect")]
    [Arguments("http://user:pw@example.test/x", "Redirect")]
    [Arguments("http://example.test:8080/x", "Redirect")]
    [Arguments("ftp://example.test/x", "Redirect")]
    [Arguments("http://", "Redirect")]
    public async Task ARedirectToATargetTheRulesRefuse_IsBlocked_AndNeverRequested(
        string target,
        string reason,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Redirect(301, target));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/start"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Blocked);
        _ = await Assert.That(result.Reason).IsEqualTo(Enum.Parse<BlockReason>(reason));
        _ = await Assert.That(server.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ARedirectToAHostThatResolvesToAPrivateAddress_IsBlockedAtConnectTime(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Redirect(301, "http://internal.test/x"));
        var probe = server.CreateProbe(new FakeTimeProvider(), host =>
            host == "internal.test" ? [IPAddress.Parse("10.0.0.5")] : [LoopbackServer.PublicAddress]
        );

        var result = await probe.CheckAsync(Link("http://example.test/start"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Blocked);
        _ = await Assert.That(result.Reason).IsEqualTo(BlockReason.Address);
        _ = await Assert.That(server.Requests.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments("127.0.0.1")]
    [Arguments("10.1.2.3")]
    [Arguments("169.254.169.254")]
    [Arguments("192.168.0.10")]
    [Arguments("::1")]
    [Arguments("fe80::1")]
    [Arguments("::ffff:127.0.0.1")]
    public async Task AHostThatResolvesToANonPublicAddress_IsNeverRequested(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200));
        var probe = server.CreateProbe(new FakeTimeProvider(), _ => [IPAddress.Parse(address)]);

        var result = await probe.CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Blocked);
        _ = await Assert.That(result.Reason).IsEqualTo(BlockReason.Address);
        _ = await Assert.That(server.Connections).IsEqualTo(0);
    }

    [Test]
    public async Task OneBlockedAddressInTheAnswer_RefusesTheWholeHost_EvenWhenOthersArePublic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200));
        var probe = server.CreateProbe(new FakeTimeProvider(), _ =>
            [LoopbackServer.PublicAddress, IPAddress.Parse("10.0.0.1"), IPAddress.Parse("8.8.8.8")]
        );

        var result = await probe.CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Blocked);
        _ = await Assert.That(server.Connections).IsEqualTo(0);
    }

    [Test]
    public async Task TheNameIsResolvedOnce_ForOneConnection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Method == "HEAD" ? LoopbackServer.Response(405) : LoopbackServer.Response(200)
        );
        var resolved = new List<string>();
        var probe = server.CreateProbe(new FakeTimeProvider(), resolved: resolved.Add);

        _ = await probe.CheckAsync(Link("http://example.test/a"), ct);

        // HEAD and GET: the first answer closes the connection, so the second request opens one more; each is resolved at connect time.
        _ = await Assert.That(resolved.Count).IsEqualTo(server.Connections);
        _ = await Assert.That(resolved.Distinct()).IsEquivalentTo(["example.test"]);
    }

    [Test]
    public async Task AnEmptyDnsAnswer_FailsWithoutBlocking(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200));
        var probe = server.CreateProbe(new FakeTimeProvider(), _ => []);

        var result = await probe.CheckAsync(Link("http://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Failed);
    }

    [Test]
    [Arguments("http://127.0.0.1/", "IpLiteral")]
    [Arguments("http://user:pw@example.test/", "UserInfo")]
    [Arguments("http://example.test:8080/", "Port")]
    [Arguments("ftp://example.test/", "Invalid")]
    public async Task TheProbe_AppliesTheUrlRules_AlsoToTheFirstAddress(
        string address,
        string reason,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200));

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(new Uri(address), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Blocked);
        _ = await Assert.That(result.Reason).IsEqualTo(Enum.Parse<BlockReason>(reason));
        _ = await Assert.That(server.Connections).IsEqualTo(0);
    }

    [Test]
    public async Task AServerThatNeverAnswers_FailsAfterTheHopLimit_OfTenSeconds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new LoopbackServer(request =>
        {
            _ = received.TrySetResult();
            return null;
        });
        var time = NewClock();

        var task = server.CreateProbe(time).CheckAsync(Link("http://example.test/a"), ct);
        // The request is on the wire: the connect limit of 5 seconds is over with, only the hop and link limits run.
        await EventOrEndAsync(task, received.Task, ct);
        var early = task.IsCompleted;
        time.Advance(TimeSpan.FromSeconds(9));
        // A limit fires inside Advance, before the probe itself has had a chance to end.
        _ = await Assert.That(time.Fired).IsEqualTo(0);
        var beforeLimit = task.IsCompleted;
        time.Advance(TimeSpan.FromSeconds(2));
        var result = await task;

        _ = await Assert.That(early).IsFalse();
        _ = await Assert.That(beforeLimit).IsFalse();
        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Failed);
    }

    [Test]
    public async Task ACancelledStop_EndsTheProbe_WithACancellation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new LoopbackServer(request =>
        {
            _ = received.TrySetResult();
            return null;
        });
        using var stop = new CancellationTokenSource();
        var cancelled = false;

        try
        {
            var task = server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("http://example.test/a"), stop.Token);
            await EventOrEndAsync(task, received.Task, ct);
            await stop.CancelAsync();
            _ = await task;
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        _ = await Assert.That(cancelled).IsTrue();
    }

    [Test]
    public async Task TheWaitForAHostSlot_DoesNotCountAgainstTheTimeLimits(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Method == "HEAD" ? LoopbackServer.Response(405) : LoopbackServer.Response(200)
        );
        var time = NewClock();
        // 30 seconds between two requests to one host: the GET waits longer than the hop limit of 10 seconds.
        var probe = server.CreateProbe(time, minInterval: TimeSpan.FromSeconds(30));

        var task = probe.CheckAsync(Link("http://example.test/a"), ct);
        await EventOrEndAsync(task, time.WaitForTimerAsync(TimeSpan.FromSeconds(30), ct), ct);
        time.Advance(TimeSpan.FromSeconds(30));
        var result = await task;

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Ok);
    }

    [Test]
    public async Task AnHttpsLink_ToAServerWithAnUntrustedCertificate_Fails_BecauseTlsIsValidated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
            "CN=example.test",
            rsa,
            System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1
        );
        var san = new System.Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder();
        san.AddDnsName("example.test");
        request.CertificateExtensions.Add(san.Build());
        using var created = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1)
        );
        var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12(
            created.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx),
            null
        );
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200), certificate);

        var result = await server.CreateProbe(new FakeTimeProvider()).CheckAsync(Link("https://example.test/a"), ct);

        _ = await Assert.That(result.Kind).IsEqualTo(ProbeKind.Failed);
        _ = await Assert.That(server.Requests.Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("example.test", true)]
    [Arguments("other.test", false)]
    public async Task ARefusedRedirectTarget_LeavesTheLinkUnchecked_OnlyOnItsOwnHost(
        string target,
        bool notChecked,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var server = new LoopbackServer(r =>
            r.Path == "/start" ? LoopbackServer.Redirect(301, $"http://{target}/x") : LoopbackServer.Response(200)
        );
        var time = new FakeTimeProvider();
        using var transport = server.CreateTransport(time);
        var probe = new LinkProbe(transport, new HostBudget(time, TimeSpan.Zero, 1), time, TimeSpan.FromSeconds(10));
        if (!notChecked)
        {
            _ = await probe.CheckAsync(Link($"http://{target}/a"), ct);
        }

        var result = await probe.CheckAsync(Link("http://example.test/start"), ct);

        _ = await Assert.That(result.NotChecked).IsEqualTo(notChecked);
    }

    [Test]
    [Arguments("https://example.test/a", "http://example.test/a", true)]
    [Arguments("https://example.test/a", "https://other.test/a", false)]
    [Arguments("http://example.test/a", "https://example.test/a", false)]
    [Arguments("http://example.test/a", "http://other.test/a", false)]
    public async Task OnlyAnHttpsToHttpRedirect_IsADowngrade(
        string from,
        string to,
        bool downgrade,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(LinkProbe.IsDowngrade(new Uri(from), new Uri(to))).IsEqualTo(downgrade);
    }
}
