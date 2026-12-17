namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;

using System.Net;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

public class ContentRoutesAuthorizationTests
{
    private const string Prefix = "/cms";

    [Test]
    [Arguments("/content")]
    [Arguments("/content/blog")]
    [Arguments("/content/blog/new")]
    [Arguments("/content/blog/edit/blog/a.md")]
    public async Task Request_Anonymous_IsChallenged(string route, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await ContentAdminHost.StartAsync(Prefix, cancellationToken);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(new Uri(Prefix + route, UriKind.Relative), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [Arguments("/content")]
    [Arguments("/content/blog")]
    [Arguments("/content/blog/new")]
    [Arguments("/content/blog/edit/blog/a.md")]
    public async Task Request_AuthenticatedWithoutPermission_IsForbidden(
        string route,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(route);
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await ContentAdminHost.StartAsync(Prefix, cancellationToken);
        using var client = AdminHost.ClientFor(app, "reader");

        using var response = await client.GetAsync(new Uri(Prefix + route, UriKind.Relative), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    [Arguments("/content", "Content")]
    [Arguments("/content/blog", "blog")]
    [Arguments("/content/blog/new", "New item in blog")]
    [Arguments("/content/blog/edit/blog/a.md", "Synthetic title")]
    public async Task Request_Permitted_RendersPageBelowThePrefix(
        string route,
        string expected,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(route);
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await ContentAdminHost.StartAsync(Prefix, cancellationToken);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(new Uri(Prefix + route, UriKind.Relative), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(html).Contains(expected);
        _ = await Assert.That(html).Contains("href=\"http://localhost/cms/content\"");
    }
}
