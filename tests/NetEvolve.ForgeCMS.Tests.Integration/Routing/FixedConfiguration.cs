namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>A site configuration provider whose value a test can replace.</summary>
internal sealed class FixedConfiguration(SiteConfiguration current) : ISiteConfigurationProvider
{
    public SiteConfiguration Current { get; set; } = current;
}
