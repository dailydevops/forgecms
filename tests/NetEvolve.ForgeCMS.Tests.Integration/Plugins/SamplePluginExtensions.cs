namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.Pulse.Extensibility;

/// <summary>The `AddXyz()` of the sample plugin package.</summary>
public static class SamplePluginExtensions
{
    public static IForgeCmsBuilder AddSample(this IForgeCmsBuilder builder, SampleContentHandler handler)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(handler);
        return builder
            .ConfigureServices(s => s.AddSingleton<IEventHandler<ContentChanged>>(handler))
            .AddForgeCmsPlugin<SamplePlugin>();
    }
}
