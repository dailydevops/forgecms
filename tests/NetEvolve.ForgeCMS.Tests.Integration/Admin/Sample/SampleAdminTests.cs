namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Sample;

using System.Net;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

public class SampleAdminTests
{
    private const string Script = "/cms/_framework/blazor.web.js";

    private static Uri Rel(string path) => new(path, UriKind.Relative);

    [Test]
    public async Task FrameworkScript_AllowedUser_IsServed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel(Script), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    /// <summary>
    /// Documented behavior: static assets below the admin prefix are public. <c>MapStaticAssets</c> is not
    /// behind the admin policy, so an anonymous request gets the framework script (200), while the shell
    /// itself challenges (401). The script is a generic framework file and carries no CMS data.
    /// </summary>
    [Test]
    public async Task FrameworkScript_AnonymousUser_IsServedAndShellIsChallenged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", true);
        using var client = factory.CreateClient();

        using var script = await client.GetAsync(Rel(Script), cancellationToken);
        using var shell = await client.GetAsync(Rel("/cms"), cancellationToken);

        _ = await Assert.That(script.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(shell.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Shell_WithDevelopmentUser_IsServed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Development", false);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Rel("/cms"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Start_OutsideDevelopment_Fails(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleFactory("Production", false);

        _ = await Assert.That(() => factory.CreateClient()).Throws<InvalidOperationException>();
    }
}
