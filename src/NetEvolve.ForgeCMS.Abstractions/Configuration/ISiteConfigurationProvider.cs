namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>Provides the current site configuration.</summary>
public interface ISiteConfigurationProvider
{
    /// <summary>Gets the current site configuration.</summary>
    SiteConfiguration Current { get; }
}
