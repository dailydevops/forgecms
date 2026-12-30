namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Kroki;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

/// <summary>A fake Kroki service: records every request and answers with a canned SVG, a status or an exception.</summary>
internal sealed class FakeKroki : HttpMessageHandler
{
    public const string Svg =
        "<?xml version=\"1.0\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>";

    public List<(HttpMethod Method, Uri? Uri, string Body)> Requests { get; } = [];

    public Func<HttpResponseMessage> Respond { get; set; } =
        () => new(HttpStatusCode.OK) { Content = new StringContent(Svg) };

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var body = "";
        if (request.Content is not null)
        {
            using var reader = new StreamReader(request.Content.ReadAsStream(cancellationToken));
            body = reader.ReadToEnd();
        }
        ;
        Requests.Add((request.Method, request.RequestUri, body));
        return Respond();
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    ) => Task.FromResult(Send(request, cancellationToken));

    public void Register(IServiceCollection services) =>
        services.AddHttpClient(KrokiOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => this);
}
