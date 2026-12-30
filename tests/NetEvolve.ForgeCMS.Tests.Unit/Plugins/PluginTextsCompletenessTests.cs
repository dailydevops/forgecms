namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Plugins.NuGet;

/// <summary>The shared completeness checks of the visitor texts of the first-party plugins (same checks as the default theme).</summary>
public partial class PluginTextsCompletenessTests
{
    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""(?:\.Format\("(?<k>\w+)"|\btexts\["(?<k>\w+)"\])""")]
    private static partial Regex Usage();

    private static string Directory(string project)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !System.IO.Directory.Exists(Path.Combine(dir.FullName, "src", project)))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "src", project);
    }

    private static Dictionary<string, string> Read(string project, Type marker, string? language)
    {
        var file = Path.Combine(
            Directory(project),
            marker.Name + (language is null ? string.Empty : "." + language) + ".resx"
        );
        return XDocument
            .Load(file)
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);
    }

    private static int[] Indexes(string value) =>
        [
            .. Placeholder()
                .Matches(value)
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Order(),
        ];

    [Test]
    [Arguments("NetEvolve.ForgeCMS.Plugins.Comments.Giscus", typeof(GiscusTexts))]
    [Arguments("NetEvolve.ForgeCMS.Plugins.GitHub", typeof(GitHubTexts))]
    [Arguments("NetEvolve.ForgeCMS.Plugins.NuGet", typeof(NuGetTexts))]
    public async Task German_HasTheSameKeysAndPlaceholdersAsEnglish_AndNoEmptyValue(string project, Type marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        var en = Read(project, marker, null);
        var de = Read(project, marker, "de");

        _ = await Assert.That(en).IsNotEmpty();
        _ = await Assert.That(en.Keys.Except(de.Keys).Concat(de.Keys.Except(en.Keys))).IsEmpty();
        _ = await Assert
            .That(en.Concat(de).Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key))
            .IsEmpty();
        _ = await Assert
            .That(en.Where(p => !Indexes(p.Value).SequenceEqual(Indexes(de[p.Key]))).Select(p => p.Key))
            .IsEmpty();
    }

    [Test]
    [Arguments("NetEvolve.ForgeCMS.Plugins.Comments.Giscus", typeof(GiscusTexts))]
    [Arguments("NetEvolve.ForgeCMS.Plugins.GitHub", typeof(GitHubTexts))]
    [Arguments("NetEvolve.ForgeCMS.Plugins.NuGet", typeof(NuGetTexts))]
    public async Task EveryKey_IsUsedByAComponent_AndEveryUsedKeyExists(string project, Type marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        var used = System
            .IO.Directory.EnumerateFiles(Directory(project), "*.razor")
            .SelectMany(f => Usage().Matches(File.ReadAllText(f)).Select(m => m.Groups["k"].Value))
            .ToHashSet();
        var keys = Read(project, marker, null).Keys.ToHashSet();

        _ = await Assert.That(keys.Except(used)).IsEmpty();
        _ = await Assert.That(used.Except(keys)).IsEmpty();
    }

    [Test]
    [Arguments(typeof(GiscusTexts), "LoadComments", "Kommentare laden", "Load comments")]
    [Arguments(typeof(GitHubTexts), "Stars", " Sterne: {0}", " Stars: {0}")]
    [Arguments(
        typeof(NuGetTexts),
        "Summary",
        ": {0} Downloads insgesamt, neueste Version {1}",
        ": {0} total downloads, latest version {1}"
    )]
    public async Task Language_ResolvesToTheNearestShippedLanguage(
        Type marker,
        string key,
        string german,
        string english
    )
    {
        var resources = new ResourceManager(marker);

        _ = await Assert.That(ForgeTexts.For(resources, "de")[key]).IsEqualTo(german);
        _ = await Assert.That(ForgeTexts.For(resources, "de-AT")[key]).IsEqualTo(german);
        _ = await Assert.That(ForgeTexts.For(resources, "en")[key]).IsEqualTo(english);
        _ = await Assert.That(ForgeTexts.For(resources, "fr")[key]).IsEqualTo(english);
        _ = await Assert.That(ForgeTexts.For(resources, "not a tag!!")[key]).IsEqualTo(english);
        _ = await Assert.That(ForgeTexts.For(resources, null)[key]).IsEqualTo(english);
    }
}
