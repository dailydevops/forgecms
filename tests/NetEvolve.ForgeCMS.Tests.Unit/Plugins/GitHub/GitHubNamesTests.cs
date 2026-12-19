namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.GitHub;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class GitHubNamesTests
{
    [Test]
    [Arguments("owner/name", true)]
    [Arguments("Owner-1/na_me.x", true)]
    [Arguments("owner", false)]
    [Arguments("/name", false)]
    [Arguments("owner/", false)]
    [Arguments("a/b/c", false)]
    [Arguments("own er/name", false)]
    [Arguments("owner/na?me", false)]
    [Arguments("owner/na%2Fme", false)]
    [Arguments("../name", false)]
    [Arguments("owner/..", false)]
    [Arguments("owner/.", false)]
    [Arguments("öwner/name", false)]
    [Arguments("", false)]
    public async Task IsValid_FollowsTheNameRules(string name, bool valid, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.That(GitHubRepositoryName.IsValid(name)).IsEqualTo(valid);
    }

    [Test]
    public async Task IsValid_LimitsTheLength(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.That(GitHubRepositoryName.IsValid(new string('a', 39) + "/" + new string('b', 100))).IsTrue();
        _ = await Assert.That(GitHubRepositoryName.IsValid(new string('a', 40) + "/b")).IsFalse();
        _ = await Assert.That(GitHubRepositoryName.IsValid("a/" + new string('b', 101))).IsFalse();
    }

    private static IForgeCmsBuilder Builder() =>
        new ServiceCollection().AddLogging().AddForgeCms().UseTempAuditDirectory();

    [Test]
    public async Task AddGitHub_InvalidName_StopsTheStart(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.That(() => Builder().AddGitHub(["a/b", "bad name"])).Throws<ArgumentException>();
    }

    [Test]
    public async Task AddGitHub_MoreThanTwentyNames_StopsTheStart(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var names = Enumerable.Range(0, 21).Select(i => $"owner/repo{i}").ToArray();

        _ = await Assert.That(() => Builder().AddGitHub(names)).Throws<ArgumentException>();
        _ = Builder().AddGitHub(names[..20]);
    }

    [Test]
    public async Task AddGitHub_Null_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.That(() => Builder().AddGitHub(null!)).Throws<ArgumentNullException>();
    }
}
