namespace NetEvolve.ForgeCMS.Tests.Unit.Forms;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Forms;

public class AddFormTests
{
    private sealed class FakeBuilder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    private static FakeBuilder Builder() => new FakeBuilder(new ServiceCollection());

    [Test]
    [Arguments("")]
    [Arguments("a b")]
    [Arguments("a/b")]
    [Arguments("<x>")]
    public async Task AddForm_WithAnInvalidName_Throws(string name) =>
        _ = await Assert.That(() => Builder().AddForm<ValidForm>(name)).Throws<ArgumentException>();

    [Test]
    public async Task AddForm_WithAnUnsupportedPropertyType_Throws() =>
        _ = await Assert.That(() => Builder().AddForm<FormWithObjectProperty>("tags")).Throws<ArgumentException>();

    [Test]
    public async Task AddForm_WithAValidForm_ReturnsTheBuilder()
    {
        var builder = Builder();

        _ = await Assert.That(builder.AddForm<ValidForm>("contact-2_x")).IsSameReferenceAs(builder);
    }

    [Test]
    public async Task Marker_OfAName_IsADynamicPlaceholder() =>
        _ = await Assert.That(FormMarker.Of("contact")).IsEqualTo("<!--forge:dynamic:form:contact-->");
}
