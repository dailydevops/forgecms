namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

public class PluginPageRightContractTests
{
    [RequiresAdminRight(CmsRight.ManageSettings)]
    private class ProtectedBase;

    private sealed class ProtectedChild : ProtectedBase;

    private static ForgePluginBuilder Builder(out ForgePluginRegistration registration)
    {
        registration = new ForgePluginRegistration(typeof(SamplePlugin), "sample");
        return new(registration);
    }

    [Test]
    public async Task Attribute_IsInherited_AndAllowsOneUsePerClass()
    {
        var usage = typeof(RequiresAdminRightAttribute).GetCustomAttribute<AttributeUsageAttribute>()!;

        _ = await Assert.That(usage.ValidOn).IsEqualTo(AttributeTargets.Class);
        _ = await Assert.That(usage.AllowMultiple).IsFalse();
        _ = await Assert.That(usage.Inherited).IsTrue();
        _ = await Assert
            .That(typeof(ProtectedChild).GetCustomAttribute<RequiresAdminRightAttribute>(inherit: true)!.Right)
            .IsEqualTo(CmsRight.ManageSettings);
    }

    [Test]
    public async Task NavigationItem_RequiredRight_DefaultsToNull_AndIsInitOnly()
    {
        var plain = new ForgeAdminNavigationItem("A", "/plugins/sample/a", 1);
        var right = plain with { RequiredRight = CmsRight.ManageSettings };

        _ = await Assert.That(plain.RequiredRight).IsNull();
        _ = await Assert.That(right.RequiredRight).IsEqualTo(CmsRight.ManageSettings);
    }

    [Test]
    public async Task Builder_ItemWithARight_IsStoredWithIt_AndTheOldOverloadStoresNone()
    {
        var builder = Builder(out var registration);

        _ = builder
            .AddAdminNavigationItem("Open", "/plugins/sample/open")
            .AddAdminNavigationItem("Closed", "/plugins/sample/closed", CmsRight.ManageSettings, 5);

        _ = await Assert.That(registration.AdminNavigation[0].RequiredRight).IsNull();
        _ = await Assert.That(registration.AdminNavigation[1].RequiredRight).IsEqualTo(CmsRight.ManageSettings);
        _ = await Assert.That(registration.AdminNavigation[1].Order).IsEqualTo(5);
    }

    [Test]
    public async Task Builder_ItemWithARight_IsValidatedLikeTheOldOverload()
    {
        var builder = Builder(out _);
        const CmsRight Right = CmsRight.ManageSettings;

        _ = await Assert.That(() => builder.AddAdminNavigationItem("x", "/content", Right)).Throws<ArgumentException>();
        _ = await Assert
            .That(() => builder.AddAdminNavigationItem("", "/plugins/sample/x", Right))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => builder.AddAdminNavigationItem(null!, "/plugins/sample/x", Right))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => builder.AddAdminNavigationItem("x", null!, Right))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Builder_ItemWithAnUndefinedRight_IsRejected()
    {
        var builder = Builder(out var registration);

        _ = await Assert
            .That(() => builder.AddAdminNavigationItem("x", "/plugins/sample/x", (CmsRight)9999))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(registration.AdminNavigation).IsEmpty();
    }
}
