namespace NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>A command was refused because the actor lacks a permission, is unknown, or may not do this to this item.</summary>
public sealed class PermissionDeniedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="PermissionDeniedException"/> class.</summary>
    public PermissionDeniedException()
        : this(null, "The command is not permitted.") { }

    /// <summary>Initializes a new instance of the <see cref="PermissionDeniedException"/> class.</summary>
    /// <param name="message">The message; fixed text, never data of the request.</param>
    public PermissionDeniedException(string message)
        : this(null, message) { }

    /// <summary>Initializes a new instance of the <see cref="PermissionDeniedException"/> class.</summary>
    /// <param name="message">The message; fixed text, never data of the request.</param>
    /// <param name="innerException">The cause.</param>
    public PermissionDeniedException(string message, Exception innerException)
        : this(null, message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="PermissionDeniedException"/> class.</summary>
    /// <param name="permission">The permission that is missing, or <see langword="null"/> when no single one is.</param>
    /// <param name="message">The message; fixed text, never data of the request.</param>
    public PermissionDeniedException(CmsRight? permission, string message)
        : base(message) => Permission = permission;

    /// <summary>Initializes a new instance of the <see cref="PermissionDeniedException"/> class.</summary>
    /// <param name="permission">The permission that is missing, or <see langword="null"/> when no single one is.</param>
    /// <param name="message">The message; fixed text, never data of the request.</param>
    /// <param name="innerException">The cause.</param>
    public PermissionDeniedException(CmsRight? permission, string message, Exception innerException)
        : base(message, innerException) => Permission = permission;

    /// <summary>Gets the missing permission, or <see langword="null"/> when no single permission is the reason.</summary>
    public CmsRight? Permission { get; }
}
