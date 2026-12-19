namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;

internal sealed class FakeSiteConfiguration(SiteConfiguration current) : ISiteConfigurationProvider
{
    public SiteConfiguration Current { get; } = current;
}
