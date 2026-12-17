namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

/// <summary>The kind of change reported by a change event. A rename is reported as <see cref="Deleted"/> plus <see cref="Created"/>.</summary>
public enum ChangeKind
{
    /// <summary>The subject was created.</summary>
    Created,

    /// <summary>The subject was updated.</summary>
    Updated,

    /// <summary>The subject was deleted.</summary>
    Deleted,
}
