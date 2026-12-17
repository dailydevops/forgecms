namespace NetEvolve.ForgeCMS.Tests.Unit.Hosting;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

internal static class TestBuilderExtensions
{
    public static IForgeCmsBuilder AddMarker(this IForgeCmsBuilder builder)
    {
        _ = builder.Services.AddSingleton("marker");
        return builder;
    }
}
