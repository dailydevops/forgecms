namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>An author as shown on an author page and in the author box.</summary>
public sealed record AuthorProfile
{
    private readonly Uri? _avatar;

    /// <summary>Initializes a new instance of the <see cref="AuthorProfile"/> class.</summary>
    /// <param name="name">The display name.</param>
    /// <param name="url">The address of the author page.</param>
    /// <param name="bio">The introduction as plain text, or <see langword="null"/>; themes render it encoded.</param>
    /// <param name="avatar">The image as a site-relative address, or <see langword="null"/>; third-party addresses are rejected.</param>
    /// <param name="links">The profile links, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">The name is empty or the avatar is not a site-relative address.</exception>
    public AuthorProfile(
        string name,
        Uri url,
        string? bio = null,
        Uri? avatar = null,
        IReadOnlyList<AuthorLink>? links = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(url);
        Name = name;
        Url = url;
        Bio = bio;
        Avatar = avatar;
        Links = links ?? [];
    }

    /// <summary>Gets the display name.</summary>
    public string Name { get; init; }

    /// <summary>Gets the address of the author page.</summary>
    public Uri Url { get; init; }

    /// <summary>Gets the introduction as plain text, or <see langword="null"/>.</summary>
    public string? Bio { get; init; }

    /// <summary>Gets the image as a site-relative address, or <see langword="null"/>; checked again on <see langword="with"/>.</summary>
    public Uri? Avatar
    {
        get => _avatar;
        init => _avatar = value is null ? null : ContractGuard.SiteRelative(value, nameof(value));
    }

    /// <summary>Gets the profile links; empty when there are none.</summary>
    public IReadOnlyList<AuthorLink> Links { get; init; }
}
