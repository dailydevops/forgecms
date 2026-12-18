namespace NetEvolve.ForgeCMS.Tests.Contracts.Authorization;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>An <see cref="ICmsAuthorizer"/> for tests that grants a fixed set of permissions to every actor.</summary>
public sealed class FixedRightsAuthorizer(IEnumerable<CmsRight> rights) : ICmsAuthorizer
{
    private readonly HashSet<CmsRight> _rights = [.. rights];

    /// <summary>Gets an authorizer that grants every permission; for shared test setups that do not test permissions.</summary>
    public static FixedRightsAuthorizer AllowAll { get; } = new(Enum.GetValues<CmsRight>());

    /// <summary>Creates an authorizer with the rights an author-level actor holds in the decided table.</summary>
    /// <returns>The authorizer.</returns>
    public static FixedRightsAuthorizer ForAuthor() =>
        new([CmsRight.CreateDraft, CmsRight.EditOwn, CmsRight.UploadAsset]);

    /// <summary>Creates an authorizer with the rights an editor-level actor holds in the decided table.</summary>
    /// <returns>The authorizer.</returns>
    public static FixedRightsAuthorizer ForEditor() =>
        new([
            CmsRight.CreateDraft,
            CmsRight.EditOwn,
            CmsRight.UploadAsset,
            CmsRight.EditAny,
            CmsRight.Publish,
            CmsRight.DeleteContent,
            CmsRight.ViewDiagnostics,
        ]);

    /// <inheritdoc/>
    public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
        ValueTask.FromResult(_rights.Contains(permission));
}
