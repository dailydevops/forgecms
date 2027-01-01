namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.GitHub;

using System.Net;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Plugins.GitHub;

public class GitHubClientTests
{
    private static GitHubClient Client(HttpMessageHandler handler, string? token = null, TimeProvider? time = null) =>
        new(handler, token, time ?? TimeProvider.System);

    private static async Task<GitHubFetchResult> FetchJson(
        string json,
        CancellationToken cancellationToken,
        HttpStatusCode status = HttpStatusCode.OK
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var handler = FakeHandler.Json(json, status);
        return await Client(handler).FetchAsync("a/b", cancellationToken);
    }

    [Test]
    public async Task Fetch_ParsesTheDocumentedShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var handler = FakeHandler.Json();

        var result = await Client(handler).FetchAsync("example-org/example-repo", cancellationToken);

        _ = await Assert.That(result.Figures).IsEqualTo(new GitHubFigures(120, 15, 7, "C#"));
        _ = await Assert
            .That(handler.Requests[0].RequestUri!.AbsoluteUri)
            .IsEqualTo("https://api.github.com/repos/example-org/example-repo");
        _ = await Assert.That(handler.Requests[0].Headers.UserAgent.ToString()).IsNotEmpty();
    }

    [Test]
    public async Task Fetch_NullLanguage_IsAccepted(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var json = FakeHandler.Body.Replace("\"language\":\"C#\"", "\"language\":null", StringComparison.Ordinal);

        var result = await FetchJson(json, cancellationToken);

        _ = await Assert.That(result.Figures).IsEqualTo(new GitHubFigures(120, 15, 7, null));
    }

    [Test]
    public async Task Fetch_SendsTheTokenOnlyAsBearerHeader_AndNotWithoutToken(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var with = FakeHandler.Json();
        using var without = FakeHandler.Json();

        _ = await Client(with, "synthetic-token").FetchAsync("a/b", cancellationToken);
        _ = await Client(without).FetchAsync("a/b", cancellationToken);

        _ = await Assert.That(with.Requests[0].Headers.Authorization!.ToString()).IsEqualTo("Bearer synthetic-token");
        _ = await Assert.That(without.Requests[0].Headers.Authorization).IsNull();
    }

    [Test]
    [Arguments(HttpStatusCode.Found)]
    [Arguments(HttpStatusCode.MovedPermanently)]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.InternalServerError)]
    public async Task Fetch_NonSuccess_IsAFailure(HttpStatusCode status, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await FetchJson("{}", cancellationToken, status);

        _ = await Assert.That(result.Figures).IsNull();
    }

    [Test]
    [Arguments("not json")]
    [Arguments("[]")]
    [Arguments("""{"stargazers_count":1,"forks_count":2}""")]
    [Arguments("""{"stargazers_count":-1,"forks_count":2,"open_issues_count":3,"language":null}""")]
    [Arguments("""{"stargazers_count":"1","forks_count":2,"open_issues_count":3,"language":null}""")]
    public async Task Fetch_InvalidBody_IsAFailure(string json, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await FetchJson(json, cancellationToken);

        _ = await Assert.That(result.Figures).IsNull();
    }

    [Test]
    public async Task Fetch_TooLargeBody_IsAFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var json = FakeHandler.Body[..^1] + ",\"x\":\"" + new string('a', GitHubClient.MaxResponseBytes) + "\"}";

        var result = await FetchJson(json, cancellationToken);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Reason).IsEqualTo("tooLarge");
    }

    [Test]
    public async Task Fetch_LongLanguage_IsCut(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var json = FakeHandler.Body.Replace("\"C#\"", "\"" + new string('x', 500) + "\"", StringComparison.Ordinal);

        var result = await FetchJson(json, cancellationToken);

        _ = await Assert.That(result.Figures!.Language!.Length).IsLessThanOrEqualTo(GitHubClient.MaxLanguageLength);
    }

    [Test]
    public async Task Fetch_Timeout_IsAFailureAfterTenSecondsOfTheClock(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var clock = new FakeTimeProvider();
        using var handler = new FakeHandler(
            async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return null!;
            }
        );

        var task = Client(handler, null, clock).FetchAsync("a/b", cancellationToken);
        clock.Advance(TimeSpan.FromSeconds(9));
        _ = await Assert.That(task.IsCompleted).IsFalse();
        clock.Advance(TimeSpan.FromSeconds(1));
        var result = await task;

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Reason).IsEqualTo("timeout");
    }

    [Test]
    public async Task Fetch_NetworkError_IsAFailureWithoutTheExceptionText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var handler = new FakeHandler((_, _) => throw new HttpRequestException("secret detail synthetic-token"));

        var result = await Client(handler, "synthetic-token").FetchAsync("a/b", cancellationToken);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Reason).IsEqualTo("network");
    }

    [Test]
    public async Task Fetch_Cancelled_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var cts = new CancellationTokenSource();
        using var handler = new FakeHandler(
            async (_, ct) =>
            {
                await cts.CancelAsync();
                ct.ThrowIfCancellationRequested();
                return null!;
            }
        );

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await Client(handler).FetchAsync("a/b", cts.Token)
        );
    }

    [Test]
    public async Task CreateHandler_DoesNotFollowRedirects(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var handler = GitHubClient.CreateHandler();

        _ = await Assert.That(handler.AllowAutoRedirect).IsFalse();
    }

    [Test]
    public async Task Fetch_ConnectionDroppedDuringTheBody_IsANetworkFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var handler = new FakeHandler((_, _) => Task.FromResult(DroppedBody.Response()));

        var result = await Client(handler).FetchAsync("a/b", cancellationToken);

        _ = await Assert.That(result.Figures).IsNull();
        _ = await Assert.That(result.Reason).IsEqualTo("network");
    }
}
