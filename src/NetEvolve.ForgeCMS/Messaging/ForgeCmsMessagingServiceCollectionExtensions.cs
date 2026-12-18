namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.Pulse;

internal static class ForgeCmsMessagingServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeMessaging(this IServiceCollection services) =>
        services
            .AddPulse(static c => c.UseDefaultEventDispatcher<ForgeEventDispatcher>())
            .AddNetEvolveForgeCMSPulseHandlers();
}
