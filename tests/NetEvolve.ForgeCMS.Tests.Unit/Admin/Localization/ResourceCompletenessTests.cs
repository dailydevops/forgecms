namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Localization;

using System.Text.RegularExpressions;
using System.Xml.Linq;

public partial class ResourceCompletenessTests
{
    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();

    private static string AdminDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(
            dir?.FullName ?? throw new InvalidOperationException("Repository root not found."),
            "src",
            "NetEvolve.ForgeCMS.Admin"
        );
    }

    /// <summary>Every neutral .resx of the admin project, discovered on disk.</summary>
    private static IEnumerable<string> NeutralFiles() =>
        Directory
            .EnumerateFiles(AdminDirectory(), "*.resx", SearchOption.AllDirectories)
            .Where(f =>
                !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains(
                    $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
                    StringComparison.Ordinal
                )
                && Path.GetFileNameWithoutExtension(f).IndexOf('.', StringComparison.Ordinal) < 0
            )
            .Order();

    private static Dictionary<string, string> Read(string file) =>
        XDocument
            .Load(file)
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);

    private static string German(string neutral) => Path.ChangeExtension(neutral, ".de.resx");

    [Test]
    public async Task Discovery_FindsTheResourceFiles()
    {
        var names = NeutralFiles().Select(f => Path.GetFileName(f)!).ToArray();

        _ = await Assert
            .That(names)
            .IsEquivalentTo([
                "AdminResources.resx",
                "AssetResources.resx",
                "CropResources.resx",
                "AuditResources.resx",
                "ContentResources.resx",
                "DiagnosticsResources.resx",
                "ImportResources.resx",
                "MigrationResources.resx",
                "SettingsResources.resx",
                "TranslationResources.resx",
            ]);
    }

    [Test]
    public async Task German_HasTheSameKeysAsTheNeutralFile()
    {
        var problems = new List<string>();
        foreach (var neutral in NeutralFiles())
        {
            if (!File.Exists(German(neutral)))
            {
                problems.Add($"{Path.GetFileName(neutral)}: no German file");
                continue;
            }

            var en = Read(neutral);
            var de = Read(German(neutral));
            problems.AddRange(en.Keys.Except(de.Keys).Select(k => $"{Path.GetFileName(neutral)}: {k} missing in de"));
            problems.AddRange(de.Keys.Except(en.Keys).Select(k => $"{Path.GetFileName(neutral)}: {k} extra in de"));
        }

        _ = await Assert.That(problems).IsEmpty();
    }

    [Test]
    public async Task German_HasNoEmptyValue()
    {
        var empty = NeutralFiles()
            .Where(f => File.Exists(German(f)))
            .SelectMany(f =>
                Read(German(f))
                    .Where(p => string.IsNullOrWhiteSpace(p.Value))
                    .Select(p => $"{Path.GetFileName(f)}: {p.Key}")
            )
            .ToArray();

        _ = await Assert.That(empty).IsEmpty();
    }

    [Test]
    public async Task German_HasTheSamePlaceholdersAsTheNeutralFile()
    {
        var mismatches = new List<string>();
        foreach (var neutral in NeutralFiles().Where(f => File.Exists(German(f))))
        {
            var en = Read(neutral);
            var de = Read(German(neutral));
            mismatches.AddRange(
                en.Where(p => de.ContainsKey(p.Key) && !Indexes(p.Value).SequenceEqual(Indexes(de[p.Key])))
                    .Select(p => $"{Path.GetFileName(neutral)}: {p.Key}")
            );
        }

        _ = await Assert.That(mismatches).IsEmpty();
    }

    [Test]
    public async Task German_KeysWithTheSameEnglishTextInContentAndDiagnostics_AreIdentical()
    {
        var admin = AdminDirectory();
        var enContent = Read(Path.Combine(admin, "Content", "ContentResources.resx"));
        var enDiagnostics = Read(Path.Combine(admin, "Diagnostics", "DiagnosticsResources.resx"));
        var deContent = Read(Path.Combine(admin, "Content", "ContentResources.de.resx"));
        var deDiagnostics = Read(Path.Combine(admin, "Diagnostics", "DiagnosticsResources.de.resx"));

        // Same key and same English text (Actions, Pages, Previous, Next, PageOf, PageTitle) must read the same in German.
        var shared = enContent
            .Keys.Intersect(enDiagnostics.Keys)
            .Where(k => enContent[k] == enDiagnostics[k])
            .ToArray();
        var different = shared.Where(k => deContent[k] != deDiagnostics[k]).ToArray();

        _ = await Assert.That(shared).IsNotEmpty();
        _ = await Assert.That(different).IsEmpty();
    }

    private static int[] Indexes(string value) =>
        [
            .. Placeholder()
                .Matches(value)
                .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                .Order(),
        ];
}
