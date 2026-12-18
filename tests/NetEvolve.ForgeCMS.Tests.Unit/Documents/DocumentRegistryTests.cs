namespace NetEvolve.ForgeCMS.Tests.Unit.Documents;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Routing;

public class DocumentRegistryTests
{
    private static readonly ReservedPathPolicy Reserved = new(
        Options.Create(new ForgeCmsOptions()),
        NullLogger<ReservedPathPolicy>.Instance
    );

    private static DocumentRegistry Create(params DocumentDefinition[] definitions)
    {
        var options = new DocumentOptions();
        foreach (var definition in definitions)
        {
            options.Definitions.Add(definition);
        }

        return new DocumentRegistry(Options.Create(options), Reserved);
    }

    private static DocumentDefinition Xml(string address) =>
        new(address, DocumentContentType.Xml, typeof(object), (_, _) => default);

    [Test]
    public async Task InvalidAddress_ThrowsAtConstruction_NamingTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var exception = Assert.Throws<InvalidOperationException>(() => Create(Xml("/Bad.xml")));

        _ = await Assert.That(exception.Message).Contains("/Bad.xml").And.Contains("invalid");
    }

    [Test]
    public async Task DefinitionWithoutSlotOrModelFactory_ThrowsAtConstruction(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var noSlot = new DocumentDefinition("/a.xml", DocumentContentType.Xml, null!, (_, _) => default);
        var noModel = new DocumentDefinition("/b.xml", DocumentContentType.Xml, typeof(object), null!);

        var first = Assert.Throws<InvalidOperationException>(() => Create(noSlot));
        var second = Assert.Throws<InvalidOperationException>(() => Create(noModel));

        _ = await Assert.That(first.Message).Contains("'/a.xml' needs a slot and a model factory");
        _ = await Assert.That(second.Message).Contains("'/b.xml' needs a slot and a model factory");
    }

    [Test]
    public async Task SeveralErrors_AreReportedTogether(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var exception = Assert.Throws<InvalidOperationException>(() => Create(Xml("/A.xml"), Xml("/media/a.xml")));

        _ = await Assert.That(exception.Message).Contains("/A.xml").And.Contains("reserved prefix");
    }

    [Test]
    public async Task ValidDefinitions_AreFoundByTheirExactAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var registry = Create(Xml("/a.xml"), Xml("/b.xml"));

        _ = await Assert.That(registry.All.Count).IsEqualTo(2);
        _ = await Assert.That(registry.Find("/a.xml")!.Address).IsEqualTo("/a.xml");
        _ = await Assert.That(registry.Find("/A.xml")).IsNull();
    }
}
