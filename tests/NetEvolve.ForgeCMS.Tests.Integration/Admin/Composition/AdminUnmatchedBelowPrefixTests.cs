namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Composition;

using System.Net;
using Microsoft.AspNetCore.TestHost;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>The admin policy decides first for every address below the prefix, whether or not an admin route exists.</summary>
public class AdminUnmatchedBelowPrefixTests
{
    private const string ExistingPage = "/admin/content/blog/edit/blog/a.md";
    private const string MissingPage = "/admin/no/such/page";

    private static Uri Rel(string path) => new(path, UriKind.Relative);

    public static IEnumerable<Func<CompositionOrder>> Orders() =>
        Enum.GetValues<CompositionOrder>().Select(o => (Func<CompositionOrder>)(() => o));

    /// <summary>Every header except <c>Date</c>, which differs per request; compared as name and values.</summary>
    private static string[] Headers(HttpResponseMessage response) =>
        [
            .. response
                .Headers.Concat(response.Content.Headers)
                .Where(h => !string.Equals(h.Key, "Date", StringComparison.OrdinalIgnoreCase))
                .OrderBy(h => h.Key, StringComparer.OrdinalIgnoreCase)
                .Select(h => h.Key.ToUpperInvariant() + "=" + string.Join("|", h.Value)),
        ];

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task Anonymous_MissingAddress_IsIndistinguishableFromExistingPage(
        CompositionOrder order,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var existing = await client.GetAsync(Rel(ExistingPage), ct);
        using var missing = await client.GetAsync(Rel(MissingPage), ct);

        _ = await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        _ = await Assert.That(missing.StatusCode).IsEqualTo(existing.StatusCode);
        _ = await Assert.That(Headers(missing)).IsEquivalentTo(Headers(existing));
        _ = await Assert
            .That(await missing.Content.ReadAsStringAsync(ct))
            .IsEqualTo(await existing.Content.ReadAsStringAsync(ct));
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task NotPermitted_MissingAddress_IsIndistinguishableFromExistingPage(
        CompositionOrder order,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, "other-role");

        using var existing = await client.GetAsync(Rel(ExistingPage), ct);
        using var missing = await client.GetAsync(Rel(MissingPage), ct);

        _ = await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        _ = await Assert.That(missing.StatusCode).IsEqualTo(existing.StatusCode);
        _ = await Assert.That(Headers(missing)).IsEquivalentTo(Headers(existing));
        _ = await Assert
            .That(await missing.Content.ReadAsStringAsync(ct))
            .IsEqualTo(await existing.Content.ReadAsStringAsync(ct));
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task Permitted_MissingAddress_AnswersNotFound(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel(MissingPage), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task AllMethods_MissingAddress_FollowThePolicy(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        var expectations = new (string? Role, HttpStatusCode Status)[]
        {
            (null, HttpStatusCode.Unauthorized),
            ("other-role", HttpStatusCode.Forbidden),
            (AdminHost.RequiredRole, HttpStatusCode.NotFound),
        };

        foreach (var (role, status) in expectations)
        {
            using var client = AdminHost.ClientFor(app, role);
            foreach (var method in new[] { "GET", "HEAD", "POST", "PUT", "DELETE", "OPTIONS" })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), Rel(MissingPage));
                using var response = await client.SendAsync(request, ct);
                _ = await Assert.That(response.StatusCode).IsEqualTo(status);
            }
        }
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task Anonymous_PostWithoutAntiforgeryToken_IsChallengedNotRejected(
        CompositionOrder order,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        foreach (var path in new[] { MissingPage, ExistingPage, "/admin/sign-out" })
        {
            using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("a", "b")]);
            using var response = await client.PostAsync(Rel(path), content, ct);
            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task Anonymous_WrongMethodOnSignOut_IsChallenged(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(Rel("/admin/sign-out"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task PathVariants_AnonymousIsChallengedNeverServerError(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        var variants = new[]
        {
            "/ADMIN/no/such/page",
            "/Admin/No/Such",
            "/admin/no/such/page/",
            "/admin//no//such",
            "/admin/no%2fsuch",
            "/admin/no%2Fsuch/%2e%2e%2f%2e%2e",
            "/admin/" + new string('a', 8000),
            "/admin/" + string.Join('/', Enumerable.Repeat("x", 500)),
        };

        foreach (
            var (role, status) in new (string?, HttpStatusCode)[]
            {
                (null, HttpStatusCode.Unauthorized),
                ("other-role", HttpStatusCode.Forbidden),
            }
        )
        {
            using var client = AdminHost.ClientFor(app, role);
            foreach (var path in variants)
            {
                using var response = await client.GetAsync(Rel(path), ct);
                _ = await Assert
                    .That((path.Length > 60 ? path[..60] : path) + " " + response.StatusCode)
                    .IsEqualTo(path[..Math.Min(60, path.Length)] + " " + status);
            }
        }
    }

    /// <summary>HttpClient resolves dot segments itself, so these reach the server unnormalized, as a raw request would.</summary>
    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task RawDotSegmentsAndEncodedDots_AnonymousIsChallenged(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);

        foreach (var path in new[] { "/admin/../no", "/admin/%2e%2e/no", "/admin/no/%2e%2e%2f" })
        {
            var context = await app.GetTestServer()
                .SendAsync(
                    c =>
                    {
                        c.Request.Method = "GET";
                        c.Request.Path = path;
                    },
                    ct
                );
            _ = await Assert.That(context.Response.StatusCode).IsEqualTo((int)HttpStatusCode.Unauthorized);
        }
    }

    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task SimilarPrefix_UnknownAddress_StaysWithTheCms(CompositionOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await ComposedHost.StartAsync(order, "/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(Rel("/administration/nothing"), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).StartsWith("<!DOCTYPE html>");
    }

    [Test]
    public async Task ChangedPolicy_ChangesExistingAndMissingAddressesAlike(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            o =>
            {
                o.RequirePolicy(p => p.RequireClaim("role", "alt"));
                o.MapRoles("role", "alt", NetEvolve.ForgeCMS.Admin.Roles.AdminRole.Admin);
            },
            "/admin",
            ct
        );

        foreach (
            var (role, existing, missing) in new (string, HttpStatusCode, HttpStatusCode)[]
            {
                ("alt", HttpStatusCode.OK, HttpStatusCode.NotFound),
                (AdminHost.RequiredRole, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            }
        )
        {
            using var client = AdminHost.ClientFor(app, role);
            using var a = await client.GetAsync(Rel("/admin"), ct);
            using var b = await client.GetAsync(Rel(MissingPage), ct);
            _ = await Assert.That(a.StatusCode).IsEqualTo(existing);
            _ = await Assert.That(b.StatusCode).IsEqualTo(missing);
        }
    }
}
