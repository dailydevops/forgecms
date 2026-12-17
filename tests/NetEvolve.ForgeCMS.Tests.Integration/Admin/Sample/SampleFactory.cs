namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Sample;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>The sample host in the given environment; with <c>synthetic</c> the dev handler is replaced by the header-driven test handler.</summary>
internal sealed class SampleFactory(string environment, bool synthetic) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _ = builder.UseEnvironment(environment);
        if (!synthetic)
        {
            return;
        }

        _ = builder.ConfigureTestServices(services =>
        {
            _ = services
                .AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
            _ = services.Configure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.SchemeName;
                o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            });
        });
    }
}
