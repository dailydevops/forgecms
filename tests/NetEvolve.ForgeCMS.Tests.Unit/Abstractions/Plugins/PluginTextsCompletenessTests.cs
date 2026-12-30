namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Plugins;

using System.Globalization;
using System.Resources;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// The shared completeness-test setup for first-party plugins: derive one class per plugin and name its project folder,
/// its resource base name and its <see cref="ResourceManager"/>. The checks are the same as for the default theme.
/// </summary>
public abstract class PluginTextsCompletenessTests
{
    /// <summary>The plugin's project folder (with the <c>.resx</c> and <c>.razor</c> files).</summary>
    protected abstract string ProjectDirectory { get; }

    /// <summary>The resource base name, for example <c>GitHubTexts</c>.</summary>
    protected abstract string ResourceName { get; }

    /// <summary>The plugin's resource manager.</summary>
    protected abstract ResourceManager Resources { get; }

    [Test]
    public async Task German_HasTheSameKeysAsEnglish() =>
        _ = await Assert.That(PluginTextsChecks.KeyDifferences(ProjectDirectory, ResourceName)).IsEmpty();

    [Test]
    public async Task BothLanguages_HaveNoEmptyValue() =>
        _ = await Assert.That(PluginTextsChecks.EmptyValues(ProjectDirectory, ResourceName)).IsEmpty();

    [Test]
    public async Task German_HasTheSamePlaceholdersAsEnglish() =>
        _ = await Assert.That(PluginTextsChecks.PlaceholderMismatches(ProjectDirectory, ResourceName)).IsEmpty();

    [Test]
    public async Task EveryKey_IsUsedByAComponent_AndEveryUsedKeyExists() =>
        _ = await Assert.That(PluginTextsChecks.UsageDifferences(ProjectDirectory, ResourceName)).IsEmpty();

    [Test]
    public async Task Culture_FallsBackFromRegionToLanguageToEnglish()
    {
        var en = PluginTextsChecks.Read(ProjectDirectory, ResourceName);
        var de = PluginTextsChecks.Read(ProjectDirectory, ResourceName, "de");
        foreach (var key in en.Keys)
        {
            _ = await Assert
                .That(ForgeTexts.For(Resources, "de-AT")[key])
                .IsEqualTo(Resources.GetString(key, CultureInfo.GetCultureInfo("de")));
            _ = await Assert.That(ForgeTexts.For(Resources, "fr")[key]).IsEqualTo(en[key]);
            _ = await Assert.That(ForgeTexts.For(Resources, null)[key]).IsEqualTo(en[key]);
            _ = await Assert.That(ForgeTexts.For(Resources, "de")[key]).IsEqualTo(de[key]);
        }
    }
}
