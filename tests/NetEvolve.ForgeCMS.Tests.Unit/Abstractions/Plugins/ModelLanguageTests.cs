namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Plugins.NuGet;

public class ModelLanguageTests
{
    [Test]
    public async Task ConsentPlaceholderModel_Language_DefaultsToNull_AndIsInitializable()
    {
        var loader = new Uri("/plugins/embed/loader.js", UriKind.Relative);

        _ = await Assert.That(new ConsentPlaceholderModel("embed", "Embed", loader).Language).IsNull();
        _ = await Assert
            .That(new ConsentPlaceholderModel("embed", "Embed", loader) { Language = "de" }.Language)
            .IsEqualTo("de");
    }

    [Test]
    public async Task GitHubModel_Language_DefaultsToNull_AndIsInitializable()
    {
        _ = await Assert.That(new GitHubModel("a/b").Language).IsNull();
        _ = await Assert.That(new GitHubModel("a/b") { Language = "de" }.Language).IsEqualTo("de");
    }

    [Test]
    public async Task NuGetModel_Language_DefaultsToNull_AndIsInitializable()
    {
        _ = await Assert.That(new NuGetModel("A.B").Language).IsNull();
        _ = await Assert.That(new NuGetModel("A.B") { Language = "de" }.Language).IsEqualTo("de");
    }
}
