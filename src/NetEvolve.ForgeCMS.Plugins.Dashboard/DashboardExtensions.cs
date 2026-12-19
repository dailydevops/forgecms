namespace NetEvolve.ForgeCMS.Plugins.Dashboard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Registration of the dashboard plugin.</summary>
public static class DashboardExtensions
{
    /// <summary>Adds the dashboard page and the in-memory listener for the built-in runtime and ASP.NET Core meters.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddDashboard(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .ConfigureServices(services =>
            {
                _ = services.AddSingleton<RuntimeMeterCollector>();
                _ = services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<RuntimeMeterCollector>());
            })
            .AddForgeCmsPlugin<DashboardPlugin>();
    }
}
