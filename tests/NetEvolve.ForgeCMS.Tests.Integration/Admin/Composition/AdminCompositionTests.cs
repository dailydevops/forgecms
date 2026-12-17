namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Composition;

using System.Net;
using Microsoft.AspNetCore.TestHost;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

public class AdminCompositionTests
{
    private static Uri Rel(string path) => new(path, UriKind.Relative);

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task Anonymous_AdminPrefix_IsChallenged(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        foreach (var path in new[] { "/admin", "/admin/", "/admin/content/blog/edit/blog/a.md", "/admin/_blazor" })
        {
            using var response = await client.GetAsync(Rel(path), ct);
            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task AuthenticatedWithoutPermission_AdminPrefix_IsForbidden(
        CompositionOrder order,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, "other-role");

        foreach (var path in new[] { "/admin", "/admin/content/blog/edit/blog/a.md" })
        {
            using var response = await client.GetAsync(Rel(path), ct);
            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        }
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task Permitted_AdminPrefix_ServesTheAdmin(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel("/admin"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(ct);
        _ = await Assert.That(body).DoesNotContain("<title>About us</title>");
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task OutsidePrefix_UnknownAddress_AnswersCmsNotFound(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel("/nowhere/at/all"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync(ct);
        _ = await Assert.That(body).StartsWith("<!DOCTYPE html>");
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task SimilarPrefix_ContentPage_IsServedByTheCms(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(Rel("/administration"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(ct);
        _ = await Assert.That(body).Contains("<title>Administration page</title>");
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task DifferentlyCasedPrefix_IsMatchedCaseInsensitively(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(Rel("/ADMIN"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task UnmatchedAddressBelowPrefix_IsNotServedByTheCms(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel("/admin/no/such/page"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync(ct);
        _ = await Assert.That(body).DoesNotContain("<!DOCTYPE html>");
    }

    public static IEnumerable<Func<CompositionOrder>> Orders() =>
        Enum.GetValues<CompositionOrder>().Select(o => (Func<CompositionOrder>)(() => o));
}
