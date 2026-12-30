namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Plugins;

using System.Globalization;
using System.Resources;

/// <summary>Runs the shared setup against a synthetic plugin, so the base class itself is exercised.</summary>
[InheritsTests]
public sealed class SamplePluginTextsCompletenessTests : PluginTextsCompletenessTests
{
    private static readonly string Directory_ = Create();

    protected override string ProjectDirectory => Directory_;

    protected override string ResourceName => "T";

    protected override ResourceManager Resources { get; } = new SampleResources();

    private static string Create()
    {
        var dir = Directory.CreateTempSubdirectory("forge-sample-").FullName;
        File.WriteAllText(
            Path.Combine(dir, "T.resx"),
            "<root><data name=\"Hello\"><value>Hi {0}</value></data></root>"
        );
        File.WriteAllText(
            Path.Combine(dir, "T.de.resx"),
            "<root><data name=\"Hello\"><value>Hallo {0}</value></data></root>"
        );
        File.WriteAllText(Path.Combine(dir, "C.razor"), """<p>@Texts.Format("Hello", 1)</p>""");
        return dir;
    }

    private sealed class SampleResources : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture) =>
            name == "Hello" ? (culture?.TwoLetterISOLanguageName == "de" ? "Hallo {0}" : "Hi {0}") : null;
    }
}
