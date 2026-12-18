namespace NetEvolve.ForgeCMS.Admin.Roles;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// What the signed-in user may do, as the pages show it. It is a snapshot for one render: read it again before each action. It only decides what the UI
/// offers; the command handlers check every action again on the server.
/// </summary>
internal sealed record AdminRights(
    CmsActor? Actor,
    bool CreateDraft,
    bool EditOwn,
    bool EditAny,
    bool Publish,
    bool DeleteContent,
    bool ViewDiagnostics
)
{
    internal static readonly AdminRights None = new(null, false, false, false, false, false, false);

    /// <summary>Reads the rights from the current actor and authorizer. No actor, or any failure, means no rights.</summary>
    internal static async ValueTask<AdminRights> ReadAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
            if (actor is null)
            {
                return None;
            }

            async ValueTask<bool> HasAsync(CmsRight right) =>
                await authorizer.HasPermissionAsync(actor, right, ct).ConfigureAwait(false);
            return new AdminRights(
                actor,
                await HasAsync(CmsRight.CreateDraft).ConfigureAwait(false),
                await HasAsync(CmsRight.EditOwn).ConfigureAwait(false),
                await HasAsync(CmsRight.EditAny).ConfigureAwait(false),
                await HasAsync(CmsRight.Publish).ConfigureAwait(false),
                await HasAsync(CmsRight.DeleteContent).ConfigureAwait(false),
                await HasAsync(CmsRight.ViewDiagnostics).ConfigureAwait(false)
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return None;
        }
    }

    /// <summary>Whether the item is visible to the user: everything for edit-any, else only own items.</summary>
    internal bool CanSee(Abstractions.Content.ContentItem item) =>
        EditAny || (Actor is not null && item.OwnerId == Actor.SubjectId);

    /// <summary>Whether the user may change the item: edit-any, or an own draft without a reserved front matter key.</summary>
    internal bool CanChange(Abstractions.Content.ContentItem item) =>
        EditAny
        || (
            EditOwn
            && item.Draft
            && Actor is not null
            && item.OwnerId == Actor.SubjectId
            && !item.Metadata.Keys.Any(k => AdminRoles.ReservedKeys.Contains(k, StringComparer.OrdinalIgnoreCase))
        );

    /// <summary>Whether the user may delete the item.</summary>
    internal bool CanDelete(Abstractions.Content.ContentItem item) =>
        DeleteContent || (EditOwn && item.Draft && Actor is not null && item.OwnerId == Actor.SubjectId);
}
