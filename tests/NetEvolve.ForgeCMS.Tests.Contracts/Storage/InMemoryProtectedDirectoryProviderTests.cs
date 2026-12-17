namespace NetEvolve.ForgeCMS.Tests.Contracts.Storage;

using NetEvolve.Extensions.TUnit;

[UnitTest]
public sealed class InMemoryProtectedDirectoryProviderTests
{
    [Test]
    public async Task GetProtectedDirectories_ReturnsNone() =>
        _ = await Assert.That(new InMemoryProtectedDirectoryProvider().GetProtectedDirectories()).IsEmpty();
}
