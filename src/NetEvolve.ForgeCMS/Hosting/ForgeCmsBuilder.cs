namespace NetEvolve.ForgeCMS.Hosting;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

internal sealed class ForgeCmsBuilder(IServiceCollection services) : IForgeCmsBuilder
{
    public IServiceCollection Services { get; } = services;
}
