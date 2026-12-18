namespace NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// The closed list of permissions the core checks. A host maps its own roles or policies to this list in an
/// <see cref="ICmsAuthorizer"/>; the list itself does not grow without a contract change.
/// </summary>
public enum CmsRight
{
    /// <summary>Create new content, as a draft.</summary>
    CreateDraft = 0,

    /// <summary>Edit and delete the own drafts.</summary>
    EditOwn = 1,

    /// <summary>Edit all content, also content of others and content without an owner.</summary>
    EditAny = 2,

    /// <summary>Publish content: save an item that is not a draft.</summary>
    Publish = 3,

    /// <summary>Delete any content.</summary>
    DeleteContent = 4,

    /// <summary>Upload new assets. Replacing an existing asset needs <see cref="EditAny"/>.</summary>
    UploadAsset = 5,

    /// <summary>Delete assets.</summary>
    DeleteAsset = 6,

    /// <summary>See the diagnostics.</summary>
    ViewDiagnostics = 7,

    /// <summary>Manage settings and migration.</summary>
    ManageSettings = 8,
}
