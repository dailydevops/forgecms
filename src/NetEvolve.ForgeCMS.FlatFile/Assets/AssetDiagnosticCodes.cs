namespace NetEvolve.ForgeCMS.FlatFile.Assets;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>Codes of the warnings the asset store reports through <c>ContentDiagnostic</c>.</summary>
internal static class AssetDiagnosticCodes
{
    /// <summary>A companion file is too large, not valid JSON, or has no <c>contentType</c> string; it is ignored.</summary>
    public const string InvalidCompanion = ContentDiagnosticCodes.InvalidCompanion;

    /// <summary>A companion file names a media type that is not on the allow-list; it is ignored.</summary>
    public const string DisallowedMediaType = ContentDiagnosticCodes.DisallowedMediaType;
}
