namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>Re-encodes the image without changing its size.</summary>
/// <param name="Output">How the result is encoded.</param>
public sealed record ConvertRequest(ImageOutputOptions Output);
