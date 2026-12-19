namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.NuGet;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class NuGetPackageIdsTests
{
    [Test]
    [Arguments("A")]
    [Arguments("NetEvolve.ForgeCMS")]
    [Arguments("my-package_2.Core")]
    [Arguments("9lives")]
    public async Task IsValid_AcceptsPackageIds(string id) =>
        _ = await Assert.That(NuGetPackageIds.IsValid(id)).IsTrue();

    [Test]
    [Arguments("")]
    [Arguments(".Leading")]
    [Arguments("Trailing.")]
    [Arguments("Double..Dot")]
    [Arguments("-Dash")]
    [Arguments("has space")]
    [Arguments("a/b")]
    [Arguments("a?b=c")]
    [Arguments("a%2Fb")]
    [Arguments("<script>")]
    [Arguments("Pa\u00e4ckage")]
    [Arguments("line\nbreak")]
    public async Task IsValid_RejectsOtherIds(string id) =>
        _ = await Assert.That(NuGetPackageIds.IsValid(id)).IsFalse();

    [Test]
    public async Task IsValid_HonorsTheLengthLimit()
    {
        _ = await Assert.That(NuGetPackageIds.IsValid(new string('a', 100))).IsTrue();
        _ = await Assert.That(NuGetPackageIds.IsValid(new string('a', 101))).IsFalse();
        _ = await Assert.That(NuGetPackageIds.IsValid(null)).IsFalse();
    }

    [Test]
    public async Task Create_KeepsOrderDropsDuplicatesAndComparesIgnoringCase()
    {
        var ids = NuGetPackageIds.Create(["B.Pkg", "A.Pkg", "b.pkg"]);

        _ = await Assert.That(ids.Ordered).IsEquivalentTo(["B.Pkg", "A.Pkg"]);
        _ = await Assert.That(ids.Contains("a.PKG")).IsTrue();
        _ = await Assert.That(ids.Contains("C.Pkg")).IsFalse();
    }

    [Test]
    public async Task Create_TwentyEntries_Works() =>
        _ = await Assert
            .That(NuGetPackageIds.Create(Enumerable.Range(0, 20).Select(i => $"P{i}")).Ordered.Count)
            .IsEqualTo(20);

    [Test]
    public async Task Create_MoreThanTwenty_Throws() =>
        _ = await Assert
            .That(() => NuGetPackageIds.Create(Enumerable.Range(0, 21).Select(i => $"P{i}")))
            .Throws<ArgumentException>();

    [Test]
    public async Task AddNuGet_InvalidEntry_StopsTheStart()
    {
        var builder = new ServiceCollection().AddLogging().AddForgeCms().UseTempAuditDirectory();

        var ex = Assert.Throws<ArgumentException>(() => builder.AddNuGet(["Good.One", "bad id"]));

        _ = await Assert.That(ex.Message).Contains("bad id");
    }

    [Test]
    public async Task AddNuGet_TooManyEntries_StopsTheStart()
    {
        var builder = new ServiceCollection().AddLogging().AddForgeCms().UseTempAuditDirectory();

        _ = await Assert
            .That(() => builder.AddNuGet(Enumerable.Range(0, 21).Select(i => $"P{i}")))
            .Throws<ArgumentException>();
    }
}
