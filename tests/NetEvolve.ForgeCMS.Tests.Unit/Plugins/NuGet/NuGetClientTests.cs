namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.NuGet;

using System.Net;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Unit.Search;

public class NuGetClientTests
{
    private static async Task<NuGetFetchResult> FetchAsync(
        FakeNuGetHandler handler,
        string id,
        CancellationToken ct,
        TimeProvider? time = null
    )
    {
        ct.ThrowIfCancellationRequested();
        using var http = new HttpClient(handler, disposeHandler: false);
        return await new NuGetClient(http, time ?? TimeProvider.System).FetchAsync(id, ct);
    }

    private static async Task<NuGetFetchResult> FetchJsonAsync(
        string json,
        string id,
        CancellationToken ct,
        HttpStatusCode status = HttpStatusCode.OK
    )
    {
        ct.ThrowIfCancellationRequested();
        using var handler = FakeNuGetHandler.Json(json, status);
        return await FetchAsync(handler, id, ct);
    }

    [Test]
    public async Task Fetch_ReadsDownloadsAndVersion(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await FetchJsonAsync(NuGetSamples.Response(), "synthetic.package", ct);

        _ = await Assert.That(result.Figures).IsEqualTo(new NuGetFigures(1234567, "2.1.0"));
    }

    [Test]
    public async Task Fetch_WithoutTotalDownloads_SumsTheVersions(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await FetchJsonAsync(NuGetSamples.Response(downloads: string.Empty), "Synthetic.Package", ct);

        _ = await Assert.That(result.Figures!.TotalDownloads).IsEqualTo(1234567);
    }

    [Test]
    public async Task Fetch_SendsOneRequestToTheFixedHostOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = FakeNuGetHandler.Json(NuGetSamples.Response());

        _ = await FetchAsync(handler, "Synthetic.Package", ct);

        var request = handler.Requests.Single();
        _ = await Assert.That(request.Method).IsEqualTo(HttpMethod.Get);
        _ = await Assert.That(request.RequestUri!.Scheme).IsEqualTo("https");
        _ = await Assert.That(request.RequestUri.Host).IsEqualTo(NuGetClient.Host);
        _ = await Assert.That(request.RequestUri.Query).Contains("packageid%3ASynthetic.Package");
        _ = await Assert.That(request.Headers.Authorization).IsNull();
    }

    [Test]
    public async Task CreateHandler_DoesNotFollowRedirectsOrKeepCookies()
    {
        using var handler = NuGetClient.CreateHandler();

        _ = await Assert.That(handler.AllowAutoRedirect).IsFalse();
        _ = await Assert.That(handler.UseCookies).IsFalse();
    }

    [Test]
    [Arguments(HttpStatusCode.Redirect)]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.InternalServerError)]
    public async Task Fetch_AnyStatusButOk_IsAFailure(HttpStatusCode status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await FetchJsonAsync(NuGetSamples.Response(), "Synthetic.Package", ct, status);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Failure).IsNotEmpty();
    }

    [Test]
    public async Task Fetch_TooLargeResponse_IsAFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var padded = NuGetSamples
            .Response()
            .Replace("A synthetic package.", new string('x', NuGetClient.MaxResponseBytes), StringComparison.Ordinal);

        var result = await FetchJsonAsync(padded, "Synthetic.Package", ct);

        _ = await Assert.That(result.Figures).IsNull();
    }

    [Test]
    public async Task Fetch_TooLargeWithoutLength_IsAFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = new FakeNuGetHandler(
            (_, _) =>
                Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StreamContent(new MemoryStream(new byte[NuGetClient.MaxResponseBytes + 1])),
                    }
                )
        );

        var result = await FetchAsync(handler, "Synthetic.Package", ct);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Failure).Contains("larger");
    }

    [Test]
    [Arguments("not json")]
    [Arguments("[]")]
    [Arguments("{\"data\":[]}")]
    [Arguments("{\"data\":[{\"id\":\"Other.Package\",\"version\":\"1.0.0\",\"totalDownloads\":1}]}")]
    [Arguments("{\"data\":[{\"id\":\"Synthetic.Package\",\"version\":\"<b>1</b>\",\"totalDownloads\":1}]}")]
    [Arguments("{\"data\":[{\"id\":\"Synthetic.Package\",\"version\":\"1.0.0\",\"totalDownloads\":-5}]}")]
    [Arguments("{\"data\":[{\"id\":\"Synthetic.Package\",\"version\":\"1.0.0\",\"totalDownloads\":\"many\"}]}")]
    [Arguments("{\"data\":[{\"id\":\"Synthetic.Package\",\"version\":\"1.0.0\"}]}")]
    public async Task Fetch_UnusableBody_IsAFailure(string json, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await FetchJsonAsync(json, "Synthetic.Package", ct);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Failure).IsNotEmpty();
    }

    [Test]
    public async Task Fetch_NetworkError_IsAFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = new FakeNuGetHandler((_, _) => throw new HttpRequestException("secret detail"));

        var result = await FetchAsync(handler, "Synthetic.Package", ct);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Failure).DoesNotContain("secret");
    }

    [Test]
    public async Task Fetch_NoAnswerWithinTenSeconds_IsAFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new RetryClock(new DateTimeOffset(2027, 5, 1, 8, 0, 0, TimeSpan.Zero));
        using var handler = new FakeNuGetHandler(
            async (_, token) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
        );

        var result = await Task.Run(
            async () =>
            {
                var pending = FetchAsync(handler, "Synthetic.Package", ct, clock);
                await clock.WaitForTimersAsync(1, ct);
                clock.Advance(NuGetClient.Timeout);
                return await pending;
            },
            ct
        );

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Failure).Contains("timed out");
    }

    [Test]
    public async Task Fetch_CancelledByTheCaller_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        using var handler = FakeNuGetHandler.Json(NuGetSamples.Response());

        _ = await Assert
            .That(async () => await FetchAsync(handler, "A", cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Fetch_ConnectionDroppedDuringTheBody_IsAFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = new FakeNuGetHandler((_, _) => Task.FromResult(DroppedBody.Response()));

        var result = await FetchAsync(handler, "Synthetic.Package", ct);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Failure).Contains("failed");
    }
}
