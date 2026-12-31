namespace NetEvolve.ForgeCMS.Abstractions.Import;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>A file an importer hands to <see cref="IImportSink.WriteAssetAsync"/>, for example a picture of an uploaded package.</summary>
/// <param name="Path">The asset path; the importer builds it from validated names, never from a client file name.</param>
/// <param name="Content">The content, read from its current position. The importer owns the stream and disposes it after the call.</param>
/// <param name="ContentType">The media type, for example <c>image/png</c>.</param>
public sealed record ImportAsset(AssetPath Path, Stream Content, string ContentType);
