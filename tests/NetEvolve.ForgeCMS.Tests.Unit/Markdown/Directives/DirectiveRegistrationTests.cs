namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Markdown.Directives;

public class DirectiveRegistrationTests
{
    private abstract class CalloutDirective : ForgeDirective<CalloutModel>;

    private abstract class NoContentDirective : ForgeDirective<NoContentModel>;

    private abstract class IntDirective : ForgeDirective<IntModel>;

    private abstract class TwoFragmentsDirective : ForgeDirective<TwoFragmentsModel>;

    private abstract class TwoCtorsDirective : ForgeDirective<TwoCtorsModel>;

    private abstract class PlainSlot : ForgeTemplate<NoContentModel>;

    private static DirectiveRegistry Registry(DirectiveTestHost host) =>
        host.Services.GetRequiredService<DirectiveRegistry>();

    private static DirectivePlaceholder Placeholder(string name, params (string Key, string Value)[] attrs) =>
        new(name, attrs.ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal), "<b>inner</b>", 0, 0);

    [Test]
    public async Task Resolve_Note_BindsKindAndContent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var bound = Registry(host).Resolve(Placeholder("note", ("kind", "warning"), ("extra", "ignored")));

        _ = await Assert.That(bound).IsNotNull();
        _ = await Assert.That(bound!.Slot).IsEqualTo(typeof(NoteDirective));
        var model = (NoteModel)bound.Model;
        _ = await Assert.That(model.Kind).IsEqualTo("warning");
        _ = await Assert.That(model.Content).IsNotNull();
    }

    [Test]
    public async Task Resolve_MissingAttribute_IsEmptyString(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var bound = Registry(host).Resolve(Placeholder("note"));

        _ = await Assert.That(((NoteModel)bound!.Model).Kind).IsEqualTo(string.Empty);
        _ = await Assert.That(host.Logs.Warnings).IsEmpty();
    }

    [Test]
    public async Task Resolve_UnknownName_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        _ = await Assert.That(Registry(host).Resolve(Placeholder("nope"))).IsNull();
        _ = await Assert.That(() => Registry(host).Resolve(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Resolve_CustomContent_IsUsed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();
        RenderFragment content = _ => { };

        var bound = Registry(host).Resolve(Placeholder("note"), content);

        _ = await Assert.That(((NoteModel)bound!.Model).Content).IsEqualTo(content);
    }

    [Test]
    public async Task AddDirective_CaseInsensitiveParametersAndNoFragment_Bind(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost(configure: b =>
            b.AddDirective<CalloutDirective>("callout").AddDirective<NoContentDirective>("plain")
        );
        var registry = Registry(host);

        var callout = (CalloutModel)registry.Resolve(Placeholder("callout", ("TITLE", "T"), ("Kind", "K")))!.Model;
        var plain = (NoContentModel)registry.Resolve(Placeholder("plain", ("title", "P")))!.Model;

        _ = await Assert.That(callout.Title).IsEqualTo("T");
        _ = await Assert.That(callout.kind).IsEqualTo("K");
        _ = await Assert.That(plain.Title).IsEqualTo("P");
    }

    [Test]
    public async Task AddDirective_LastRegistrationOfNameWins(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost(configure: b => b.AddDirective<NoContentDirective>("note"));

        var bound = Registry(host).Resolve(Placeholder("note", ("title", "x")));

        _ = await Assert.That(bound!.Slot).IsEqualTo(typeof(NoContentDirective));
    }

    [Test]
    public async Task AddDirective_UnsupportedModelConstructor_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        var builder = services.AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(() => builder.AddDirective<IntDirective>("a")).Throws<ArgumentException>();
        _ = await Assert.That(() => builder.AddDirective<TwoFragmentsDirective>("b")).Throws<ArgumentException>();
        _ = await Assert.That(() => builder.AddDirective<TwoCtorsDirective>("c")).Throws<ArgumentException>();
    }

    [Test]
    public async Task AddDirective_NotADirective_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = new ServiceCollection().AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(() => builder.AddDirective<PlainSlot>("plain")).Throws<ArgumentException>();
    }

    [Test]
    [Arguments("")]
    [Arguments("no te")]
    [Arguments("a_b")]
    [Arguments("a:b")]
    public async Task AddDirective_InvalidName_Throws(string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = new ServiceCollection().AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(() => builder.AddDirective<NoContentDirective>(name)).Throws<ArgumentException>();
    }

    [Test]
    public async Task AddDirective_NullArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = new ServiceCollection().AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(() => builder.AddDirective<NoContentDirective>(null!)).Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => ForgeDirectiveBuilderExtensions.AddDirective<NoContentDirective>(null!, "x"))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Render_CustomDirective_IsRecognized(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost(configure: b => b.AddDirective<NoContentDirective>("my-box"));

        var html = await host.RenderAsync("::my-box{title=\"t\"}", cancellationToken);

        _ = await Assert.That(html).IsEqualTo("<forge-directive name=\"my-box\" attr-title=\"t\"></forge-directive>\n");
        _ = await Assert.That(host.Logs.Warnings).IsEmpty();
    }
}
