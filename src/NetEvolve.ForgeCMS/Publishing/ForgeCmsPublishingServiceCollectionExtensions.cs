namespace NetEvolve.ForgeCMS.Publishing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsPublishingServiceCollectionExtensions
{
    // The scheduler is always registered; it does nothing while no page has a publishAt.
    internal static IServiceCollection AddForgePublishing(this IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(PublishingScheduler)))
        {
            return services;
        }

        _ = services.AddSingleton(sp => new PublishingScheduler(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<ILogger<PublishingScheduler>>()
        ));
        _ = services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<PublishingScheduler>());
        _ = services.AddSingleton<IEventHandler<ContentChanged>, PublishingWakeHandler>();
        return services;
    }
}
