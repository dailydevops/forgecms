namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Sample;

using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

/// <summary>The sample's development sign-in: the role comes from <c>Sample:DevelopmentAuth:Role</c>, the default is admin.</summary>
public class SampleDevelopmentRoleTests
{
    private sealed class RoleFactory(string? role) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            _ = builder.UseEnvironment("Development");
            if (role is not null)
            {
                _ = builder.UseSetting("Sample:DevelopmentAuth:Role", role);
            }
        }
    }

    private static async Task<(HttpStatusCode Status, string Html)> GetAsync(
        string? role,
        string path,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var factory = new RoleFactory(role);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    [Test]
    [Arguments(null, true)]
    [Arguments("", true)]
    [Arguments("admin", true)]
    [Arguments("editor", true)]
    [Arguments("author", false)]
    public async Task Diagnostics_FollowsTheConfiguredRole(string? role, bool allowed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var (status, html) = await GetAsync(role, "/cms/diagnostics", ct);

        _ = await Assert.That(status).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert
            .That(html.Contains("not permitted for your role", StringComparison.Ordinal))
            .IsEqualTo(!allowed);
    }

    [Test]
    public async Task Start_WithUnknownRole_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => GetAsync("root", "/cms", ct));
    }
}
