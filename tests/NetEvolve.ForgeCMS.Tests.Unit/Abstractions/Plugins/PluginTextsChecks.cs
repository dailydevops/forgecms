namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Plugins;

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

/// <summary>
/// The completeness checks for the visitor texts of a plugin (<c>{Name}.resx</c> and <c>{Name}.de.resx</c> next to the <c>.razor</c> files).
/// Each method returns the problems found; empty means complete.
/// </summary>
internal static partial class PluginTextsChecks
{
    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""\bT(?:exts)?(?:\["(?<k>\w+)"\]|\.Format\("(?<k>\w+)")""")]
    private static partial Regex Usage();

    internal static Dictionary<string, string> Read(string directory, string name, string? language = null) =>
        XDocument
            .Load(Path.Combine(directory, language is null ? $"{name}.resx" : $"{name}.{language}.resx"))
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);

    internal static IEnumerable<string> KeyDifferences(string directory, string name)
    {
        var en = Read(directory, name);
        var de = Read(directory, name, "de");
        return en
            .Keys.Except(de.Keys)
            .Select(k => $"{k} missing in de")
            .Concat(de.Keys.Except(en.Keys).Select(k => $"{k} missing in en"));
    }

    internal static IEnumerable<string> EmptyValues(string directory, string name) =>
        Read(directory, name)
            .Concat(Read(directory, name, "de"))
            .Where(p => string.IsNullOrWhiteSpace(p.Value))
            .Select(p => p.Key);

    internal static IEnumerable<string> PlaceholderMismatches(string directory, string name)
    {
        var en = Read(directory, name);
        var de = Read(directory, name, "de");
        return en.Where(p => de.ContainsKey(p.Key) && !Indexes(p.Value).SequenceEqual(Indexes(de[p.Key])))
            .Select(p => p.Key);
    }

    internal static IEnumerable<string> UsageDifferences(string directory, string name)
    {
        var used = Directory
            .EnumerateFiles(directory, "*.razor")
            .SelectMany(f => Usage().Matches(File.ReadAllText(f)).Select(m => m.Groups["k"].Value))
            .ToHashSet();
        var keys = Read(directory, name).Keys.ToHashSet();
        return keys.Except(used).Select(k => $"{k} unused").Concat(used.Except(keys).Select(k => $"{k} undefined"));
    }

    private static int[] Indexes(string value) =>
        [
            .. Placeholder()
                .Matches(value)
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Order(),
        ];
}
