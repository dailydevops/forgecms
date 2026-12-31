namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using System.Net;
using System.Text;

/// <summary>A fake HTTP translation API; the derived classes speak the request and response format of one API.</summary>
internal abstract class FakeHttpBackend : FakeBackend
{
    public HttpRequestMessage? LastRequest { get; private set; }

    protected abstract (IReadOnlyList<string> Texts, string? Source, string? Target) Parse(string body, Uri uri);

    protected abstract string Render(IReadOnlyList<string> outputs);

    public HttpMessageHandler Handler => new RequestHandler(this);

    private sealed class RequestHandler(FakeHttpBackend owner) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            owner.LastRequest = request;
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var (texts, source, target) = owner.Parse(body, request.RequestUri!);
            var outputs = owner.Handle(texts, source, target);
            if (owner.TimesOut)
            {
                throw new TaskCanceledException("timed out", new TimeoutException());
            }

            if (owner.FailStatus is { } status && owner.Requests >= owner.FailFromRequest)
            {
                return new HttpResponseMessage(status) { Content = new StringContent($"invalid key {Secret}") };
            }

            var content = owner.Malformed ? $"<html>{Secret}</html>" : owner.Render(outputs);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json"),
            };
        }
    }
}
