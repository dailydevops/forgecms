namespace NetEvolve.ForgeCMS.Tests.Unit.Placements;

using NetEvolve.ForgeCMS.Abstractions.Placements;

public class PlacementTests
{
    [Test]
    public async Task Constructor_ValidValues_ExposesThem(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var p = new Placement("post-card", new AspectRatio(16, 9), [320, 640]);

        _ = await Assert.That(p.Name).IsEqualTo("post-card");
        _ = await Assert.That(p.AspectRatio.ToString()).IsEqualTo("16:9");
        _ = await Assert.That(p.Sizes.SequenceEqual([320, 640])).IsTrue();
    }

    [Test]
    [Arguments("")]
    [Arguments("Post")]
    [Arguments("-a")]
    [Arguments("a b")]
    public async Task Constructor_InvalidName_Throws(string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => new Placement(name, new AspectRatio(1, 1), [10])).Throws<ArgumentException>();
    }

    [Test]
    public async Task Constructor_DefaultAspectRatio_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => new Placement("a", default, [10])).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(new int[0])]
    [Arguments(new[] { 0, 10 })]
    [Arguments(new[] { -5 })]
    [Arguments(new[] { 20, 10 })]
    [Arguments(new[] { 10, 10 })]
    public async Task Constructor_InvalidSizes_Throws(int[] sizes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => new Placement("a", new AspectRatio(1, 1), sizes)).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 0)]
    [Arguments(-1, 1)]
    public async Task AspectRatio_NonPositive_Throws(int w, int h, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => new AspectRatio(w, h)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task AspectRatio_Parse_RoundTrips(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var r = AspectRatio.Parse("21:9");

        _ = await Assert.That(r).IsEqualTo(new AspectRatio(21, 9));
        _ = await Assert.That(r.Value).IsEqualTo(21d / 9);
    }

    [Test]
    [Arguments("16")]
    [Arguments("a:b")]
    [Arguments("0:1")]
    [Arguments("-1:1")]
    [Arguments("1:2:3")]
    public async Task AspectRatio_ParseInvalid_Throws(string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => AspectRatio.Parse(text)).Throws<FormatException>();
    }
}
