namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.GitHub;

using System.Net;
using System.Text;

/// <summary>A fake handler with synthetic responses; no request leaves the process.</summary>
internal sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    internal List<HttpRequestMessage> Requests { get; } = [];

    internal const string Body =
        """{"id":1,"name":"example-repo","full_name":"example-org/example-repo","private":false,"stargazers_count":120,"forks_count":15,"open_issues_count":7,"language":"C#","watchers_count":120}""";

    internal static FakeHandler Json(string json = Body, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(Reply(json, status)));

    internal static HttpResponseMessage Reply(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(request);
        return respond(request, cancellationToken);
    }
}
