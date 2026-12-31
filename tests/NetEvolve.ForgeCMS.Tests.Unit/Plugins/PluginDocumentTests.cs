namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Plugins;
using NetEvolve.ForgeCMS.Routing;

public class PluginDocumentTests
{
    private static readonly ReservedPathPolicy Reserved = new(
        Options.Create(new ForgeCmsOptions()),
        NullLogger<ReservedPathPolicy>.Instance
    );

    private static ValueTask<PluginDocumentModel> Model(IServiceProvider sp, CancellationToken ct) =>
        ValueTask.FromResult(new PluginDocumentModel("x"));

    private static (ForgePluginRegistration Registration, IForgePluginBuilder Builder) Plugin(string name = "geo")
    {
        var registration = new ForgePluginRegistration(typeof(PluginDocumentTests), name);
        return (registration, new ForgePluginBuilder(registration));
    }

    private static IForgePluginBuilder Add(IForgePluginBuilder builder, string address) =>
        builder.AddDocument<PluginDocumentSlot, PluginDocumentComponent, PluginDocumentModel>(
            address,
            ForgeDocumentContentType.Text,
            Model
        );

    [Test]
    public async Task AddDocument_RecordsTheDocument_AndImpliesTheTemplate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (registration, builder) = Plugin();

        _ = Add(builder, "/llms.txt");

        var document = registration.Documents.Single();
        _ = await Assert.That(document.Address).IsEqualTo("/llms.txt");
        _ = await Assert.That(document.ContentType).IsEqualTo(ForgeDocumentContentType.Text);
        _ = await Assert.That(document.Slot).IsEqualTo(typeof(PluginDocumentSlot));
        _ = await Assert.That(document.Component).IsEqualTo(typeof(PluginDocumentComponent));
        _ = await Assert.That(document.Model).IsEqualTo(typeof(PluginDocumentModel));
        _ = await Assert
            .That(registration.Templates.Single())
            .IsEqualTo(new ForgePluginTemplate(typeof(PluginDocumentSlot), typeof(PluginDocumentComponent)));
        var model = await document.CreateModel(null!, CancellationToken.None);
        _ = await Assert.That(model).IsEqualTo(new PluginDocumentModel("x"));
    }

    [Test]
    public async Task AddDocument_SeveralDocumentsOnOneSlot_IsNotAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (registration, builder) = Plugin();

        _ = Add(Add(builder, "/llms.txt"), "/llms-full.txt");

        _ = await Assert.That(registration.Documents.Count).IsEqualTo(2);
        _ = await Assert.That(registration.Templates.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AddDocument_OtherComponentForTheSameSlot_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, builder) = Plugin();
        _ = Add(builder, "/llms.txt");

        _ = await Assert
            .That(() =>
                builder.AddDocument<PluginDocumentSlot, OtherPluginDocumentComponent, PluginDocumentModel>(
                    "/other.txt",
                    ForgeDocumentContentType.Text,
                    Model
                )
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task AddDocument_SameAddressTwice_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, builder) = Plugin();
        _ = Add(builder, "/llms.txt");

        _ = await Assert.That(() => Add(builder, "/llms.txt")).Throws<ArgumentException>();
    }

    [Test]
    [Arguments("llms.txt")]
    [Arguments("/")]
    [Arguments("")]
    [Arguments("/LLMS.txt")]
    [Arguments("/llms.txt/")]
    [Arguments("/llms")]
    [Arguments("/a//b.txt")]
    [Arguments("/.txt")]
    [Arguments("/.hidden.txt")]
    [Arguments("/a b.txt")]
    public async Task AddDocument_InvalidAddress_Throws(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (registration, builder) = Plugin();

        _ = await Assert.That(() => Add(builder, address)).Throws<ArgumentException>();
        _ = await Assert.That(registration.Documents).IsEmpty();
        _ = await Assert.That(registration.Templates).IsEmpty();
    }

    [Test]
    public async Task AddDocument_NullArgumentsAndUndefinedContentType_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, builder) = Plugin();

        _ = await Assert.That(() => Add(builder, null!)).Throws<ArgumentNullException>();
        _ = await Assert
            .That(() =>
                builder.AddDocument<PluginDocumentSlot, PluginDocumentComponent, PluginDocumentModel>(
                    "/a.txt",
                    ForgeDocumentContentType.Text,
                    null!
                )
            )
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() =>
                builder.AddDocument<PluginDocumentSlot, PluginDocumentComponent, PluginDocumentModel>(
                    "/a.txt",
                    (ForgeDocumentContentType)99,
                    Model
                )
            )
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ContentTypes_MirrorTheCoreList(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(Enum.GetNames<ForgeDocumentContentType>())
            .IsEquivalentTo(Enum.GetNames<DocumentContentType>());
        foreach (var name in Enum.GetNames<DocumentContentType>())
        {
            _ = await Assert
                .That((int)Enum.Parse<ForgeDocumentContentType>(name))
                .IsEqualTo((int)Enum.Parse<DocumentContentType>(name));
        }
    }

    [Test]
    [Arguments("/sitemap.xml", null)]
    [Arguments("/llms.txt", null)]
    [Arguments("/a/b-c_d.1/e.xml", null)]
    [Arguments("/", "it must not end with '/'")]
    [Arguments("", "it must start with '/' and be at most 200 characters long")]
    [Arguments("x.xml", "it must start with '/' and be at most 200 characters long")]
    [Arguments("/a/.b.xml", "every segment must consist of a-z, 0-9, '.', '_' and '-' and not start with '.'")]
    [Arguments("/a//b.xml", "every segment must consist of a-z, 0-9, '.', '_' and '-' and not start with '.'")]
    [Arguments("/A.xml", "every segment must consist of a-z, 0-9, '.', '_' and '-' and not start with '.'")]
    [Arguments("/a.html", "the last segment must end with '.xml' or '.txt'")]
    [Arguments("/a.xml/", "it must not end with '/'")]
    public async Task AddressRules_AreCheckedByTheSingleHelper(string address, string? reason, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(ForgePluginRules.ValidateDocumentAddress(address)).IsEqualTo(reason);
    }

    [Test]
    public async Task Validator_TwoPluginsAtOneAddress_NamesBoth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (first, firstBuilder) = Plugin("geo");
        var (second, secondBuilder) = Plugin("other");
        _ = Add(firstBuilder, "/llms.txt");
        _ = Add(secondBuilder, "/llms.txt");

        var result = new PluginConflictValidator([first, second]).Validate(null, new ForgePluginOptions());

        _ = await Assert.That(result.Failed).IsTrue();
        _ = await Assert.That(result.FailureMessage).Contains("'/llms.txt'").And.Contains("geo").And.Contains("other");
    }

    [Test]
    public async Task Validator_DifferentAddresses_IsFine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (first, firstBuilder) = Plugin("geo");
        var (second, secondBuilder) = Plugin("other");
        _ = Add(firstBuilder, "/llms.txt");
        _ = Add(secondBuilder, "/other.txt");

        var result = new PluginConflictValidator([first, second]).Validate(null, new ForgePluginOptions());

        _ = await Assert.That(result.FailureMessage ?? string.Empty).DoesNotContain("document address");
    }

    [Test]
    public async Task Registry_PluginAgainstCoreDocument_Fails_NamingThePlugin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new DocumentOptions();
        options.Definitions.Add(new("/robots.txt", DocumentContentType.Text, typeof(object), (_, _) => default));
        options.Definitions.Add(new("/robots.txt", DocumentContentType.Text, typeof(object), (_, _) => default, "geo"));

        var errors = DocumentRegistry.Validate(options, Reserved);

        _ = await Assert.That(errors.Single()).Contains("'/robots.txt'").And.Contains("'geo'");
    }

    [Test]
    public async Task Registry_TwoCoreDocumentsAtOneAddress_StaysLaterWins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new DocumentOptions();
        options.Definitions.Add(new("/a.xml", DocumentContentType.Xml, typeof(object), (_, _) => default));
        options.Definitions.Add(new("/a.xml", DocumentContentType.Text, typeof(object), (_, _) => default));

        var registry = new DocumentRegistry(Options.Create(options), Reserved);

        _ = await Assert.That(registry.Find("/a.xml")!.ContentType).IsEqualTo(DocumentContentType.Text);
    }

    [Test]
    public async Task Registry_PluginOnAReservedPrefix_Fails_NamingThePlugin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new DocumentOptions();
        options.Definitions.Add(new("/media/a.xml", DocumentContentType.Xml, typeof(object), (_, _) => default, "geo"));

        var errors = DocumentRegistry.Validate(options, Reserved);

        _ = await Assert.That(errors.Single()).Contains("reserved prefix").And.Contains("'geo'");
    }
}
