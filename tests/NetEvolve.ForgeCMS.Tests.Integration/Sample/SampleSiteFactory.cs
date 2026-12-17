namespace NetEvolve.ForgeCMS.Tests.Integration.Sample;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

/// <summary>The sample host in the given environment with the dev handler as the host configures it and optional settings.</summary>
internal sealed class SampleSiteFactory(string environment, params (string Key, string Value)[] settings)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _ = builder.UseEnvironment(environment);
        foreach (var (key, value) in settings)
        {
            _ = builder.UseSetting(key, value);
        }
    }
}
