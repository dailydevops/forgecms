namespace NetEvolve.ForgeCMS.Tests.Unit.DynamicSlots;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.DynamicSlots;

public class DynamicSlotSetTests
{
    private sealed class FakeBuilder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    [Test]
    public async Task MarkDynamic_RegistersTheSlot_ForTheFrozenSet()
    {
        var services = new ServiceCollection();
        _ = new FakeBuilder(services).MarkDynamic<Footer>().MarkDynamic<Sidebar>();
        _ = services.AddOptions<DynamicSlotOptions>();
        using var provider = services.BuildServiceProvider();

        var set = new DynamicSlotSet(
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<DynamicSlotOptions>>().Value
        );

        _ = await Assert.That(set.IsEmpty).IsFalse();
        _ = await Assert.That(set.IsDynamic(typeof(Footer))).IsTrue();
        _ = await Assert.That(set.IsDynamic(typeof(Header))).IsFalse();
    }

    [Test]
    [Arguments("/about", "/about/", true)]
    [Arguments("/about/", "/about", true)]
    [Arguments("/", "/", true)]
    [Arguments("/about", "/other", false)]
    public async Task IsExportable_IgnoresATrailingSlash(string listed, string address, bool expected)
    {
        var options = new DynamicSlotOptions();
        options.ExportablePaths.Add(listed);

        var set = new DynamicSlotSet(options);

        _ = await Assert.That(set.IsExportable(address)).IsEqualTo(expected);
    }

    [Test]
    public async Task Validate_AcceptsLayoutPartsAndContentSlots()
    {
        var options = new DynamicSlotOptions();
        options.Slots.Add(typeof(Footer));
        options.Slots.Add(typeof(PostLayout));

        var result = new DynamicSlotValidator().Validate(null, options);

        _ = await Assert.That(result.Succeeded).IsTrue();
    }

    [Test]
    public async Task Validate_RejectsASlotWhoseModelCannotBeRebuilt_AndNamesIt()
    {
        var options = new DynamicSlotOptions();
        options.Slots.Add(typeof(Navigation));
        options.Slots.Add(typeof(Footer));

        var result = new DynamicSlotValidator().Validate(null, options);

        _ = await Assert.That(result.Failed).IsTrue();
        _ = await Assert.That(result.FailureMessage).Contains("Navigation").And.DoesNotContain("Footer,");
    }
}
