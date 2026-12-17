namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions;

using NetEvolve.ForgeCMS.Abstractions.Routing;

public class ReservedPrefixSetTests
{
    [Test]
    [Arguments("/media")]
    [Arguments("/Media/logo.png")]
    [Arguments("/_framework/x")]
    [Arguments("/_content")]
    [Arguments("/_BLAZOR")]
    [Arguments("/_forgecms/x")]
    public async Task Default_ReservesTheFixedPrefixesPerSegment(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        _ = await Assert.That(ReservedPrefixSet.Default.IsReserved(path)).IsTrue();
    }

    [Test]
    [Arguments("/")]
    [Arguments("/mediax")]
    [Arguments("/x/media")]
    [Arguments("/api")]
    public async Task Default_DoesNotReserveOtherPaths(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        _ = await Assert.That(ReservedPrefixSet.Default.IsReserved(path)).IsFalse();
    }

    [Test]
    public async Task HostPrefixes_AreAddedToTheFixedOnes_SegmentExactAndCaseInsensitive(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var set = new ReservedPrefixSet(["/api", "/a/b"]);

        _ = await Assert.That(set.IsReserved("/api")).IsTrue();
        _ = await Assert.That(set.IsReserved("/API/x")).IsTrue();
        _ = await Assert.That(set.IsReserved("/a/b/c")).IsTrue();
        _ = await Assert.That(set.IsReserved("/apix")).IsFalse();
        _ = await Assert.That(set.IsReserved("/a/bc")).IsFalse();
        _ = await Assert.That(set.IsReserved("/a")).IsFalse();
        _ = await Assert.That(set.IsReserved("/media/x")).IsTrue();
        _ = await Assert.That(ReservedPrefixSet.FixedPrefixes).Contains("/_forgecms");
    }

    [Test]
    public async Task NullArguments_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(() => new ReservedPrefixSet(null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(() => ReservedPrefixSet.Default.IsReserved(null!)).Throws<ArgumentNullException>();
    }
}
