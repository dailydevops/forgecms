namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;

using System.Xml.Linq;
using NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>The audit view looks up <c>Action{value}</c> and <c>TargetType{value}</c>; every enum value needs both texts.</summary>
public sealed class AuditResourceKeysTests
{
    private static string Dir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(
            dir?.FullName ?? throw new InvalidOperationException("Repository root not found."),
            "src",
            "NetEvolve.ForgeCMS.Admin",
            "Audit"
        );
    }

    private static HashSet<string> Keys(string file) =>
        XDocument
            .Load(file)
            .Root!.Elements("data")
            .Where(d => !string.IsNullOrWhiteSpace((string?)d.Element("value")))
            .Select(d => (string)d.Attribute("name")!)
            .ToHashSet(StringComparer.Ordinal);

    public static IEnumerable<string> Files() => ["AuditResources.resx", "AuditResources.de.resx"];

    [Test]
    [MethodDataSource(nameof(Files))]
    public async Task EveryEnumValue_HasAKey(string file)
    {
        var keys = Keys(Path.Combine(Dir(), file));
        var expected = Enum.GetNames<AuditAction>()
            .Select(n => $"Action{n}")
            .Concat(Enum.GetNames<AuditTargetType>().Select(n => $"TargetType{n}"));

        var missing = expected.Where(k => !keys.Contains(k)).ToArray();

        _ = await Assert.That(missing).IsEmpty();
    }
}
