namespace NetEvolve.ForgeCMS.HotReload;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>Chooses <see cref="HotReloadRoot"/> while hot reload is on. Registered in Development only.</summary>
internal sealed class HotReloadRootProvider(IHostEnvironment environment, IOptions<ForgeCmsOptions> options)
    : IRootComponentProvider
{
    public Type? Root =>
        environment.IsDevelopment() && options.Value.EnableHotReload != false ? typeof(HotReloadRoot) : null;
}
