namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Metadata of a stored asset.</summary>
public sealed record AssetInfo
{
    /// <summary>Gets the identifier.</summary>
    public required AssetId Id { get; init; }

    /// <summary>Gets the path.</summary>
    public required AssetPath Path { get; init; }

    /// <summary>Gets the media type, for example <c>image/png</c>.</summary>
    public required string ContentType { get; init; }

    /// <summary>Gets the size in bytes.</summary>
    public required long Length { get; init; }

    /// <summary>Gets the version token.</summary>
    public required AssetVersion Version { get; init; }

    /// <summary>Gets the time of the last modification.</summary>
    public required DateTimeOffset LastModified { get; init; }
}
