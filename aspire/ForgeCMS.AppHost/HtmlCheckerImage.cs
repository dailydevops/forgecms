/// <summary>The pin of the Nu HTML Checker image (issue #63), kept out of the top-level program so it can be tested.</summary>
internal static class HtmlCheckerImage
{
    internal const string Unset = "UNSET";

    /// <summary>Throws when the tag or the digest is empty or still the placeholder <c>UNSET</c>.</summary>
    internal static void EnsurePinned(string? tag, string? digest)
    {
        if (IsMissing(tag) || IsMissing(digest))
        {
            throw new InvalidOperationException(
                "The Nu HTML Checker image is not pinned: set htmlCheckerImageTag and htmlCheckerImageDigest in aspire/ForgeCMS.AppHost/Program.cs (values come from issue #63)."
            );
        }
    }

    /// <summary>The image reference with tag and digest, for example <c>ghcr.io/validator/validator:latest@sha256:...</c>.</summary>
    internal static string Reference(string tag, string digest)
    {
        EnsurePinned(tag, digest);
        return $"ghcr.io/validator/validator:{tag}@{digest}";
    }

    private static bool IsMissing(string? value) => string.IsNullOrWhiteSpace(value) || value == Unset;
}
