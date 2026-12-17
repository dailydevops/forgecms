namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class ForgeModelTests
{
    private sealed record Marker(string Value);

    private sealed record Other(int Value);

    private static readonly HeaderModel Header = new("Site", new NavigationModel([]));

    [Test]
    public async Task GetExtension_NotSet_ReturnsNull() => await Assert.That(Header.GetExtension<Marker>()).IsNull();

    [Test]
    public async Task WithExtension_ThenGet_ReturnsValue()
    {
        var model = Header.WithExtension(new Marker("a"));

        _ = await Assert.That(model.GetExtension<Marker>()).IsEqualTo(new Marker("a"));
    }

    [Test]
    public async Task WithExtension_DoesNotChangeOriginal()
    {
        _ = Header.WithExtension(new Marker("a"));

        _ = await Assert.That(Header.GetExtension<Marker>()).IsNull();
    }

    [Test]
    public async Task WithExtension_KeepsRuntimeType()
    {
        var model = Header.WithExtension(new Marker("a"));

        _ = await Assert.That(model).IsTypeOf<HeaderModel>();
    }

    [Test]
    public async Task WithExtension_SameTypeTwice_ReplacesValue()
    {
        var model = Header.WithExtension(new Marker("a")).WithExtension(new Marker("b"));

        _ = await Assert.That(model.GetExtension<Marker>()).IsEqualTo(new Marker("b"));
    }

    [Test]
    public async Task WithExtension_DifferentTypes_AreIndependent()
    {
        var model = Header.WithExtension(new Marker("a")).WithExtension(new Other(1));

        _ = await Assert.That(model.GetExtension<Marker>()).IsEqualTo(new Marker("a"));
        _ = await Assert.That(model.GetExtension<Other>()).IsEqualTo(new Other(1));
    }

    [Test]
    public void WithExtension_Null_Throws() =>
        Assert.Throws<ArgumentNullException>(() => Header.WithExtension<Marker>(null!));
}
