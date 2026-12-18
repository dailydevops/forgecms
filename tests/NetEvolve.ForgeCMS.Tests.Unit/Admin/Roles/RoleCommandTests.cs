namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Every action of the rights table, sent straight through the mediator (no page, no endpoint) as each role.
/// The decisive code is the core's command checks together with the admin's role authorizer.
/// </summary>
public class RoleCommandTests
{
    private const string Me = "author-1";
    private const string Other = "other-2";

    private static ContentItem Item(
        string path,
        bool draft = true,
        IReadOnlyDictionary<string, object?>? metadata = null
    ) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "blog",
            Path = new ContentPath(path),
            Title = "T",
            Draft = draft,
            Metadata = metadata ?? new Dictionary<string, object?>(),
        };

    private static IMediator Mediator(RoleHost host, out IServiceScope scope)
    {
        scope = host.Context.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IMediator>();
    }

    private static async Task<bool> Allowed(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (PermissionDeniedException)
        {
            return false;
        }
    }

    // action name, role claim, expected. Each action builds its own fixture so that the cases are independent.
    public static IEnumerable<(string Action, string Role, bool Expected)> Matrix()
    {
        foreach (
            var (action, author, editor, admin) in new (string, bool, bool, bool)[]
            {
                ("create-draft", true, true, true),
                ("create-published", false, true, true),
                ("create-index-md", false, true, true),
                ("create-with-permalink", false, true, true),
                ("create-with-owner-key", false, true, true),
                ("edit-own-draft", true, true, true),
                ("edit-foreign-draft", false, true, true),
                ("edit-own-published", false, true, true),
                ("publish-own-draft", false, true, true),
                ("delete-own-draft", true, true, true),
                ("delete-foreign-draft", false, true, true),
                ("delete-own-published", false, true, true),
                ("upload-new-asset", true, true, true),
                ("replace-asset", false, true, true),
                ("delete-asset", false, false, true),
            }
        )
        {
            yield return (action, RoleHost.AuthorClaim, author);
            yield return (action, RoleHost.EditorClaim, editor);
            yield return (action, RoleHost.AdminClaim, admin);
        }
    }

    [Test]
    [MethodDataSource(nameof(Matrix))]
    public async Task Action_ForRole_IsAllowedOrRefused(string action, string role, bool expected)
    {
        using var host = new RoleHost(role, Me);
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;
        var asset = new AssetPath("media/a.png");
        var assetVersion = default(AssetVersion?);
        if (action is "replace-asset" or "delete-asset")
        {
            var info = await host.Assets.SaveAsync(asset, new MemoryStream([1]), "image/png", null, default);
            assetVersion = info.Version;
        }

        var ownDraft = await host.SeedAsync("own", Me);
        var foreignDraft = await host.SeedAsync("foreign", Other);
        var ownPublished = await host.SeedAsync("own-pub", Me, draft: false);

        Func<Task> run = action switch
        {
            "create-draft" => () => Send(mediator, Item("blog/new.md"), null),
            "create-published" => () => Send(mediator, Item("blog/new.md", draft: false), null),
            "create-index-md" => () => Send(mediator, Item("blog/_index.md"), null),
            "create-with-permalink" => () =>
                Send(
                    mediator,
                    Item("blog/new.md", metadata: new Dictionary<string, object?> { ["permalink"] = "/x" }),
                    null
                ),
            "create-with-owner-key" => () =>
                Send(
                    mediator,
                    Item("blog/new.md", metadata: new Dictionary<string, object?> { ["owner"] = "someone" }),
                    null
                ),
            "edit-own-draft" => () => Send(mediator, ownDraft with { Title = "Changed" }, ownDraft.Version),
            "edit-foreign-draft" => () => Send(mediator, foreignDraft with { Title = "Changed" }, foreignDraft.Version),
            "edit-own-published" => () => Send(mediator, ownPublished with { Title = "Changed" }, ownPublished.Version),
            "publish-own-draft" => () => Send(mediator, ownDraft with { Draft = false }, ownDraft.Version),
            "delete-own-draft" => () =>
                mediator.SendAsync(new DeleteContent(ownDraft.Path, ownDraft.Version!.Value), default),
            "delete-foreign-draft" => () =>
                mediator.SendAsync(new DeleteContent(foreignDraft.Path, foreignDraft.Version!.Value), default),
            "delete-own-published" => () =>
                mediator.SendAsync(new DeleteContent(ownPublished.Path, ownPublished.Version!.Value), default),
            "upload-new-asset" => () =>
                mediator.SendAsync<SaveAsset, AssetInfo>(
                    new SaveAsset(
                        new AssetPath("media/new.png"),
                        new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
                        "image/png",
                        null
                    ),
                    default
                ),
            "replace-asset" => () =>
                mediator.SendAsync<SaveAsset, AssetInfo>(
                    new SaveAsset(
                        asset,
                        new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
                        "image/png",
                        assetVersion
                    ),
                    default
                ),
            "delete-asset" => () => mediator.SendAsync(new DeleteAsset(asset, assetVersion!.Value), default),
            _ => throw new InvalidOperationException(action),
        };

        _ = await Assert.That(await Allowed(run)).IsEqualTo(expected);
    }

    private static Task<ContentItem> Send(IMediator mediator, ContentItem item, ContentVersion? expected) =>
        mediator.SendAsync<SaveContent, ContentItem>(new SaveContent(item, expected), default);

    [Test]
    public async Task SignedInWithoutMappedRole_IsRefusedForEveryCommand()
    {
        using var host = new RoleHost(RoleHost.ViewerClaim, Me);
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;

        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/new.md"), null))).IsFalse();
        _ = await Assert
            .That(
                await Allowed(() =>
                    mediator.SendAsync<SaveAsset, AssetInfo>(
                        new SaveAsset(new AssetPath("a.png"), new MemoryStream([1]), "image/png", null),
                        default
                    )
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task NoRoleClaimAtAll_IsRefused()
    {
        using var host = new RoleHost(null, Me);
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;

        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/new.md"), null))).IsFalse();
    }

    [Test]
    public async Task Create_StoresTheSubjectOfTheSignInAsOwner_NotAValueOfTheCommand()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, Me);
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;

        var saved = await mediator.SendAsync<SaveContent, ContentItem>(
            new SaveContent(Item("blog/new.md") with { OwnerId = Other }, null),
            default
        );

        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
    }

    [Test]
    public async Task RoleRemovedDuringTheSession_RefusesTheNextCommandWithoutANotification()
    {
        using var host = new RoleHost(RoleHost.EditorClaim, Me);
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;
        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/a.md", draft: false), null))).IsTrue();

        // The state provider now answers without a role; nothing raises AuthenticationStateChanged.
        host.State.Replace(Me, null, raise: false);

        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/b.md"), null))).IsFalse();
    }

    [Test]
    public async Task RoleDowngradedDuringTheSession_AppliesToTheNextCommand()
    {
        using var host = new RoleHost(RoleHost.EditorClaim, Me);
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;
        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/a.md", draft: false), null))).IsTrue();

        host.State.Replace(Me, RoleHost.AuthorClaim, raise: true);

        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/b.md", draft: false), null))).IsFalse();
        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/c.md"), null))).IsTrue();
    }

    [Test]
    public async Task SubjectChangedDuringTheSession_NeverKeepsTheOldRights()
    {
        using var host = new RoleHost(RoleHost.AdminClaim, "admin-1");
        var mediator = Mediator(host, out var scope);
        using var scopeLease = scope;
        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/a.md", draft: false), null))).IsTrue();

        host.State.Replace("author-9", RoleHost.AuthorClaim, raise: false);

        // A cached actor of the first user is paired with the new user's roles: the authorizer sees a different subject and says no.
        _ = await Assert.That(await Allowed(() => Send(mediator, Item("blog/b.md"), null))).IsFalse();
    }
}
