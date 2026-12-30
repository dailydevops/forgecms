namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using NetEvolve.ForgeCMS.Abstractions.Migration;

public sealed class MigrationStoreDescriptorTests
{
    [Test]
    public async Task Constructor_ValidName_KeepsValues()
    {
        var descriptor = new MigrationStoreDescriptor("flat", MigrationStoreKind.Assets, "Files");

        _ = await Assert.That(descriptor.Name).IsEqualTo("flat");
        _ = await Assert.That(descriptor.Kind).IsEqualTo(MigrationStoreKind.Assets);
        _ = await Assert.That(descriptor.Description).IsEqualTo("Files");
    }

    [Test]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments(" padded")]
    [Arguments("padded ")]
    [Arguments("a\u0001b")]
    public async Task Constructor_InvalidName_Throws(string name) =>
        _ = await Assert
            .That(() => new MigrationStoreDescriptor(name, MigrationStoreKind.Content))
            .Throws<ArgumentException>();

    [Test]
    public async Task Constructor_NullName_Throws() =>
        _ = await Assert
            .That(() => new MigrationStoreDescriptor(null!, MigrationStoreKind.Content))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task Constructor_TooLongName_Throws() =>
        _ = await Assert
            .That(() =>
                new MigrationStoreDescriptor(
                    new string('a', MigrationStoreDescriptor.MaxNameLength + 1),
                    MigrationStoreKind.Content
                )
            )
            .Throws<ArgumentException>();

    [Test]
    public async Task Constructor_UndefinedKind_Throws() =>
        _ = await Assert
            .That(() => new MigrationStoreDescriptor("x", (MigrationStoreKind)42))
            .Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task MigrationOptions_DryRunDefaultsToTrue()
    {
        _ = await Assert.That(new MigrationOptions().DryRun).IsTrue();
        _ = await Assert.That(new MigrationOptions().Progress).IsNull();
    }

    [Test]
    public async Task UnknownMigrationStoreException_CarriesNameAndKind()
    {
        var exception = new UnknownMigrationStoreException("nope", MigrationStoreKind.Assets, "source");

        _ = await Assert.That(exception.StoreName).IsEqualTo("nope");
        _ = await Assert.That(exception.Kind).IsEqualTo(MigrationStoreKind.Assets);
        _ = await Assert.That(exception.ParamName).IsEqualTo("source");
        _ = await Assert.That(exception.Message).Contains("nope");
    }
}
