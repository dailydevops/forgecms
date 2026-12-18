namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;

public class AssetResourcesTests
{
    public static IEnumerable<string> Keys() =>
        [.. Enum.GetValues<UploadRejectionReason>().Select(AssetActions.ReasonKey), .. AssetActions.ErrorKeys];

    [Test]
    [Arguments("en")]
    [Arguments("de")]
    public async Task EveryErrorKey_HasATextInBothLanguages(string culture)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            using var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
            var l = services.GetRequiredService<IStringLocalizer<AssetResources>>();

            var missing = Keys().Where(k => l[k].ResourceNotFound || string.IsNullOrWhiteSpace(l[k].Value)).ToArray();

            _ = await Assert.That(missing).IsEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
