namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The public site with the real admin preview authorizer: every mapped role previews a foreign draft, nobody else does.</summary>
public class AdminPreviewReadsAllTests
{
    private const string RoleHeader = "X-Test-Role";

    private static async Task<RoutingHost> StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/theirs.md", "Theirs", "Theirs body", StandardSite.Meta(("draft", true))),
            ],
            services: s =>
            {
                _ = s.AddAuthorization();
                _ = s.AddForgeCmsAdmin(o =>
                {
                    o.RequirePolicy(p => p.RequireClaim("role", "a", "e", "v"));
                    o.MapRoles("role", "a", AdminRole.Author);
                    o.MapRoles("role", "e", AdminRole.Editor);
                });
            },
            endpoints: app =>
                app.Use(
                    (context, next) =>
                    {
                        if (context.Request.Headers.TryGetValue(RoleHeader, out var role))
                        {
                            context.User = new ClaimsPrincipal(
                                new ClaimsIdentity([new Claim("role", role.ToString()), new Claim("sub", "me")], "Test")
                            );
                        }

                        return next();
                    }
                ),
            cancellationToken: ct
        );
        var current = (await host.Parts.Store.GetAsync(new ContentPath("pages/theirs.md"), ct))!;
        _ = await host.Parts.Store.SaveAsync(current with { OwnerId = "someone-else" }, current.Version, ct);
        return host;
    }

    private static Action<IHeaderDictionary> As(string role) => h => h[RoleHeader] = role;

    [Test]
    [Arguments("a")]
    [Arguments("e")]
    public async Task MappedRole_PreviewsAForeignDraft_WithNoStore(string role, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/theirs", headers: As(role), cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Theirs body");
        _ = await Assert.That(response.Header("Cache-Control")).Contains("no-store");
    }

    [Test]
    [Arguments(null)]
    [Arguments("v")]
    public async Task AnonymousOrWithoutMappedRole_SeesNoDraft(string? role, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/theirs", headers: role is null ? null : As(role), cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).DoesNotContain("Theirs body");
    }
}
