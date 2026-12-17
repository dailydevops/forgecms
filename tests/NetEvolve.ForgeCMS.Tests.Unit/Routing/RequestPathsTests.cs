namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Routing;

public class RequestPathsTests
{
    [Test]
    [Arguments("/")]
    [Arguments("/about")]
    [Arguments("/a/b/c")]
    [Arguments("/caf\u00e9")]
    public async Task IsAcceptable_PlainPath_IsTrue(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(RequestPaths.IsAcceptable(path)).IsTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("about")]
    [Arguments("//host")]
    [Arguments("/\\host")]
    [Arguments("/a\\b")]
    [Arguments("/a\u0000b")]
    [Arguments("/a\rb")]
    [Arguments("/a\u0085b")]
    public async Task IsAcceptable_Invalid_IsFalse(string? path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(RequestPaths.IsAcceptable(path)).IsFalse();
    }

    [Test]
    public async Task IsAcceptable_Length_IsLimitedTo2048(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(RequestPaths.IsAcceptable("/" + new string('a', 2047))).IsTrue();
        _ = await Assert.That(RequestPaths.IsAcceptable("/" + new string('a', 2048))).IsFalse();
    }
}
