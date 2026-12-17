namespace NetEvolve.ForgeCMS.Rendering;

/// <summary>The not-found page.</summary>
/// <param name="RequestedPath">The requested path; it is shown as encoded text only.</param>
internal sealed record NotFoundTarget(string RequestedPath) : RenderTarget;
