namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Plugins;

public class PluginTextsChecksTests
{
    private static string Resx(params (string Key, string Value)[] data) =>
        "<root>"
        + string.Concat(data.Select(d => $"<data name=\"{d.Key}\"><value>{d.Value}</value></data>"))
        + "</root>";

    private static DirectoryInfo Create(string en, string de, string razor)
    {
        var dir = Directory.CreateTempSubdirectory("forge-texts-");
        File.WriteAllText(Path.Combine(dir.FullName, "T.resx"), en);
        File.WriteAllText(Path.Combine(dir.FullName, "T.de.resx"), de);
        File.WriteAllText(Path.Combine(dir.FullName, "C.razor"), razor);
        return dir;
    }

    [Test]
    public async Task CompleteSetup_HasNoProblems()
    {
        var dir = Create(
            Resx(("Hello", "Hi {0}")),
            Resx(("Hello", "Hallo {0}")),
            """<p>@Texts.Format("Hello", 1)</p>"""
        );
        try
        {
            _ = await Assert.That(PluginTextsChecks.KeyDifferences(dir.FullName, "T")).IsEmpty();
            _ = await Assert.That(PluginTextsChecks.EmptyValues(dir.FullName, "T")).IsEmpty();
            _ = await Assert.That(PluginTextsChecks.PlaceholderMismatches(dir.FullName, "T")).IsEmpty();
            _ = await Assert.That(PluginTextsChecks.UsageDifferences(dir.FullName, "T")).IsEmpty();
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Test]
    public async Task BrokenSetup_IsReportedByEveryCheck()
    {
        var dir = Create(
            Resx(("A", "a {0}"), ("B", "b"), ("Unused", "u")),
            Resx(("A", "a"), ("B", ""), ("OnlyDe", "d")),
            """<p>@Texts["A"] @Texts["B"] @T["Ghost"]</p>"""
        );
        try
        {
            _ = await Assert.That(PluginTextsChecks.KeyDifferences(dir.FullName, "T")).Count().IsEqualTo(2);
            _ = await Assert.That(PluginTextsChecks.EmptyValues(dir.FullName, "T")).IsEquivalentTo(["B"]);
            _ = await Assert.That(PluginTextsChecks.PlaceholderMismatches(dir.FullName, "T")).IsEquivalentTo(["A"]);
            _ = await Assert
                .That(PluginTextsChecks.UsageDifferences(dir.FullName, "T"))
                .IsEquivalentTo(["Unused unused", "Ghost undefined"]);
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
