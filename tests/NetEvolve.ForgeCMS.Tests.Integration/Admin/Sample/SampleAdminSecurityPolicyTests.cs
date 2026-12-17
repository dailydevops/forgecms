namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Sample;

using System.Net;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SampleAdminSecurityPolicyTests
{
    private const string DefaultPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private static Uri Rel(string path) => new(path, UriKind.Relative);

    [Test]
    [Arguments(AdminHost.RequiredRole, "/cms", HttpStatusCode.OK)]
    [Arguments(null, "/cms", HttpStatusCode.Unauthorized)]
    [Arguments("other-role", "/cms", HttpStatusCode.Forbidden)]
    [Arguments(AdminHost.RequiredRole, "/cms/does-not-exist", HttpStatusCode.NotFound)]
    public async Task AdminResponse_CarriesExactlyTheDefaultPolicy(
        string? role,
        string path,
        HttpStatusCode expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var logs = new LogCapture();
        await using var factory = new SampleFactory("Development", true, logs);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Rel(path));
        if (role is not null)
        {
            request.Headers.Add(TestAuthHandler.RoleHeader, role);
        }

        using var response = await client.SendAsync(request, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(expected);
        var policies = response.Headers.GetValues("Content-Security-Policy").ToList();
        _ = await Assert.That(policies).HasSingleItem();
        _ = await Assert.That(policies[0]).IsEqualTo(DefaultPolicy);
        _ = await Assert
            .That(
                logs.Entries.Any(e =>
                    e.Level >= LogLevel.Warning
                    && e.Message.Contains("already has the header", StringComparison.Ordinal)
                )
            )
            .IsFalse();
    }
}
