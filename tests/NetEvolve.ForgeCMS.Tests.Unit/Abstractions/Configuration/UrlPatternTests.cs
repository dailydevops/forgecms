namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

public class UrlPatternTests
{
    [Test]
    [Arguments("/{path}")]
    [Arguments("/posts/{slug}")]
    [Arguments("/a/b/{path}/c")]
    public async Task Valid_IsAccepted(string value)
    {
        _ = await Assert.That(UrlPattern.TryCreate(value, out var pattern)).IsTrue();
        _ = await Assert.That(pattern.Value).IsEqualTo(value);
        _ = await Assert.That(pattern.ToString()).IsEqualTo(value);
        _ = await Assert.That(new UrlPattern(value)).IsEqualTo(pattern);
    }

    [Test]
    [Arguments("")]
    [Arguments("posts/{slug}")]
    [Arguments("/posts\\{slug}")]
    [Arguments("/posts//{slug}")]
    [Arguments("/posts/")]
    [Arguments("/./{slug}")]
    [Arguments("/../{slug}")]
    [Arguments("/po sts/{slug}")]
    [Arguments("/posts")]
    [Arguments("/{slug}/{path}")]
    [Arguments("/{slug}/{slug}")]
    [Arguments("/{id}")]
    [Arguments("/{slug")]
    [Arguments("/slug}")]
    [Arguments("/{{slug}}")]
    [Arguments("/po{st}s/{slug}")]
    public async Task Invalid_ThrowsAndTryCreateFails(string value)
    {
        _ = await Assert.That(() => new UrlPattern(value)).Throws<ArgumentException>();
        _ = await Assert.That(UrlPattern.TryCreate(value, out var pattern)).IsFalse();
        _ = await Assert.That(pattern).IsEqualTo(default(UrlPattern));
    }

    [Test]
    public async Task Null_ThrowsAndTryCreateFails()
    {
        _ = await Assert.That(() => new UrlPattern(null!)).Throws<ArgumentException>();
        _ = await Assert.That(UrlPattern.TryCreate(null, out _)).IsFalse();
    }

    [Test]
    public async Task Default_ToStringIsEmpty() =>
        _ = await Assert.That(default(UrlPattern).ToString()).IsEqualTo(string.Empty);
}
