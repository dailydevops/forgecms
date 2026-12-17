namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

public class MessagingTests
{
    [Test]
    public async Task ChangeKind_HasThreeValues() =>
        _ = await Assert
            .That(Enum.GetValues<ChangeKind>())
            .IsEquivalentTo([ChangeKind.Created, ChangeKind.Updated, ChangeKind.Deleted]);

    [Test]
    public async Task ContentChanged_CarriesValues()
    {
        var id = ContentId.New();
        var e = new ContentChanged
        {
            ContentId = id,
            Path = new ContentPath("a/b.md"),
            Kind = ChangeKind.Updated,
            Version = new ContentVersion("v2"),
        };
        _ = await Assert.That(e.ContentId).IsEqualTo(id);
        _ = await Assert.That(e.Path.Value).IsEqualTo("a/b.md");
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(e.Version).IsEqualTo(new ContentVersion("v2"));
        await AssertEvent(e);
    }

    [Test]
    public async Task ContentChanged_DeletedHasNoVersion()
    {
        var e = new ContentChanged
        {
            ContentId = ContentId.New(),
            Path = new ContentPath("a.md"),
            Kind = ChangeKind.Deleted,
        };
        _ = await Assert.That(e.Version).IsNull();
    }

    [Test]
    public async Task AssetChanged_CarriesValues()
    {
        var id = AssetId.New();
        var e = new AssetChanged
        {
            AssetId = id,
            Path = new AssetPath("m/x.png"),
            Kind = ChangeKind.Created,
            Version = new AssetVersion("v1"),
        };
        _ = await Assert.That(e.AssetId).IsEqualTo(id);
        _ = await Assert.That(e.Path.Value).IsEqualTo("m/x.png");
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(e.Version).IsEqualTo(new AssetVersion("v1"));
        await AssertEvent(e);
    }

    [Test]
    public async Task AssetChanged_DeletedHasNoVersion()
    {
        var e = new AssetChanged
        {
            AssetId = AssetId.New(),
            Path = new AssetPath("x.png"),
            Kind = ChangeKind.Deleted,
        };
        _ = await Assert.That(e.Version).IsNull();
    }

    [Test]
    public async Task SiteConfigurationChanged_CarriesKind()
    {
        var e = new SiteConfigurationChanged { Kind = ChangeKind.Updated };
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Updated);
        await AssertEvent(e);
    }

    [Test]
    public async Task Commands_CarryValues()
    {
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "posts",
            Path = new ContentPath("p.md"),
            Title = "T",
            Body = "b",
        };
        var save = new SaveContent(item, new ContentVersion("v1"));
        _ = await Assert.That(save.Item).IsEqualTo(item);
        _ = await Assert.That(save.ExpectedVersion).IsEqualTo(new ContentVersion("v1"));
        _ = await Assert.That(save is ICommand<ContentItem>).IsTrue();

        var del = new DeleteContent(item.Path, new ContentVersion("v1"));
        _ = await Assert.That(del.Path).IsEqualTo(item.Path);
        _ = await Assert.That(del.ExpectedVersion).IsEqualTo(new ContentVersion("v1"));
        _ = await Assert.That(del is ICommand).IsTrue();

        using var stream = new MemoryStream();
        var sa = new SaveAsset(new AssetPath("x.png"), stream, "image/png", null);
        _ = await Assert.That(sa.Path.Value).IsEqualTo("x.png");
        _ = await Assert.That(sa.Content).IsSameReferenceAs(stream);
        _ = await Assert.That(sa.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(sa.ExpectedVersion).IsNull();
        _ = await Assert.That(sa is ICommand<AssetInfo>).IsTrue();

        var da = new DeleteAsset(new AssetPath("x.png"), new AssetVersion("v1"));
        _ = await Assert.That(da.Path.Value).IsEqualTo("x.png");
        _ = await Assert.That(da.ExpectedVersion).IsEqualTo(new AssetVersion("v1"));
        _ = await Assert.That(da is ICommand).IsTrue();

        save.CorrelationId = "c";
        save.CausationId = "d";
        _ = await Assert.That(save.CorrelationId).IsEqualTo("c");
        _ = await Assert.That(save.CausationId).IsEqualTo("d");
        del.CorrelationId = "c";
        sa.CorrelationId = "c";
        da.CorrelationId = "c";
        del.CausationId = "d";
        sa.CausationId = "d";
        da.CausationId = "d";
        _ = await Assert.That(da.CausationId).IsEqualTo("d");
    }

    private static async Task AssertEvent(IEvent e)
    {
        _ = await Assert.That(e.Id).IsNotNullOrEmpty();
        e.CorrelationId = "c";
        e.CausationId = "d";
        e.PublishedAt = DateTimeOffset.UnixEpoch;
        _ = await Assert.That(e.CorrelationId).IsEqualTo("c");
        _ = await Assert.That(e.CausationId).IsEqualTo("d");
        _ = await Assert.That(e.PublishedAt).IsEqualTo(DateTimeOffset.UnixEpoch);
    }
}
