namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DraftFolderRedirectTests
{
    private const string Unknown = "/zzzzzzzzzz1";

    private static string Normalize(RoutingResponse response, string path) =>
        $"{response.Status}|{string.Join('|', response.Headers.Where(h => h.Key != "Content-Length").OrderBy(h => h.Key, StringComparer.Ordinal).Select(h => $"{h.Key}={h.Value}"))}||"
        + response.Body.Replace(path, "{p}", StringComparison.Ordinal);

    [Test]
    [Arguments("/hidden", "")]
    [Arguments("/hidden//", "")]
    [Arguments("/hidden", "?a=1")]
    public async Task DraftFolderPage_PlainForm_RevealsTheRedirectOnlyToAPermittedRequest(
        string path,
        string query,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var unknown = await host.GetAsync(Unknown, query, cancellationToken: ct);

        var anonymous = await host.GetAsync(path, query, cancellationToken: ct);
        var callsBefore = authorizer!.Calls;
        var permitted = await host.GetAsync(path, query, headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(Normalize(anonymous, path)).IsEqualTo(Normalize(unknown, Unknown));
        _ = await Assert.That(anonymous.Header("Location")).IsEmpty();
        _ = await Assert.That(permitted.Status).IsEqualTo(301);
        _ = await Assert.That(permitted.Header("Location")).IsEqualTo("/hidden/" + query);
        _ = await Assert.That(permitted.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(authorizer.Calls).IsGreaterThan(callsBefore);
    }

    [Test]
    public async Task DraftFolderPage_SlashForm_IsTheSameDraftAsBefore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var unknown = await host.GetAsync(Unknown, cancellationToken: ct);

        var anonymous = await host.GetAsync("/hidden/", cancellationToken: ct);
        var permitted = await host.GetAsync("/hidden/", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(Normalize(anonymous, "/hidden/")).IsEqualTo(Normalize(unknown, Unknown));
        _ = await Assert.That(permitted.Status).IsEqualTo(200);
        _ = await Assert.That(permitted.Body).Contains("data-preview=\"yes\"");
        _ = await Assert.That(permitted.Header("Cache-Control")).IsEqualTo("no-store, private");
    }
}
