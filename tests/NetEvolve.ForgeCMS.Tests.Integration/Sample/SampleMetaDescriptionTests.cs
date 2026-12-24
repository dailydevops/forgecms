namespace NetEvolve.ForgeCMS.Tests.Integration.Sample;

using System.Text.RegularExpressions;

public sealed partial class SampleMetaDescriptionTests
{
    [GeneratedRegex("<meta name=\"description\" content=\"([^\"]+)\"")]
    private static partial Regex Description();

    [Test]
    [Arguments("/")]
    [Arguments("/about/")]
    [Arguments("/docs/configuration/")]
    [Arguments("/posts/")]
    public async Task Page_OfTheSampleContent_HasANonEmptyMetaDescription(
        string path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var factory = new SampleSiteFactory("Production");
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync(new Uri(path, UriKind.Relative), cancellationToken);

        var match = Description().Match(html);
        _ = await Assert.That(match.Success).IsTrue();
        _ = await Assert.That(match.Groups[1].Value.Trim()).IsNotEmpty();
    }
}
