namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>How an image is fitted into the requested size. Neither mode ever enlarges an image.</summary>
public enum ImageFit
{
    /// <summary>Keeps the aspect ratio; the result fits inside the box.</summary>
    Inside,

    /// <summary>Keeps the aspect ratio and fills the box; the overhang is cut off around the center. Needs both width and height.</summary>
    Cover,
}
