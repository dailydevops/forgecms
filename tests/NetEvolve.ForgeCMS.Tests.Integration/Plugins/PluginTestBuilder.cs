namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>An <see cref="IForgeCmsBuilder"/> over a service collection, for tests that configure after the host exists.</summary>
internal sealed class PluginTestBuilder(IServiceCollection services) : IForgeCmsBuilder
{
    public IServiceCollection Services { get; } = services;
}
