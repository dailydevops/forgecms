namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>Scales the image down to a box. An image that is already smaller keeps its size.</summary>
public sealed record ResizeRequest
{
    /// <summary>Gets the width of the box; <see langword="null"/> leaves it open. At least one of width and height is required.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height of the box; <see langword="null"/> leaves it open.</summary>
    public int? Height { get; init; }

    /// <summary>Gets how the image is fitted into the box. The default is <see cref="ImageFit.Inside"/>.</summary>
    public ImageFit Fit { get; init; } = ImageFit.Inside;

    /// <summary>Gets how the result is encoded.</summary>
    public ImageOutputOptions Output { get; init; } = new();
}
