namespace NetEvolve.ForgeCMS.Uploads;

/// <summary>The file types an upload may have. SVG and everything else is not on the list.</summary>
internal enum UploadKind
{
    Png,
    Jpeg,
    Gif,
    WebP,
    Avif,
    Pdf,
}
