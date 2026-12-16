namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="NotFound"/>.</summary>
/// <param name="RequestedPath">The path that was not found.</param>
public sealed record NotFoundModel(string RequestedPath) : ForgeModel;
