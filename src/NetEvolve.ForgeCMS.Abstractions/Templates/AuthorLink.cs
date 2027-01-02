namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A link of an author profile. Only absolute <c>http</c> and <c>https</c> addresses are accepted.</summary>
public sealed record AuthorLink
{
    private readonly Uri _url = null!;

    /// <summary>Initializes a new instance of the <see cref="AuthorLink"/> class.</summary>
    /// <param name="title">The visible text.</param>
    /// <param name="url">The target; absolute, with the scheme <c>http</c> or <c>https</c>.</param>
    /// <exception cref="ArgumentException">The scheme is not allowed, the address is relative or the title is empty.</exception>
    public AuthorLink(string title, Uri url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title;
        Url = url;
    }

    /// <summary>Gets the visible text.</summary>
    public string Title { get; init; }

    /// <summary>Gets the target; checked again on <see langword="with"/>.</summary>
    public Uri Url
    {
        get => _url;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!value.IsAbsoluteUri || value.Scheme is not ("http" or "https"))
            {
                throw new ArgumentException("Only absolute http and https addresses are allowed.", nameof(value));
            }

            _url = value;
        }
    }
}
