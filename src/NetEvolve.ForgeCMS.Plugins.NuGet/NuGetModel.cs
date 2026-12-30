namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="NuGetDirective"/>, bound from <c>::nuget{id="Package.Id"}</c>.</summary>
/// <param name="Id">The value of the <c>id</c> attribute (author input; only a name on the host's list gets figures).</param>
public sealed record NuGetModel(string Id) : ForgeModel
{
    /// <summary>Gets the page language as a BCP 47 tag (for example <c>de-AT</c>) for the visitor texts, or <see langword="null"/> for English.</summary>
    public string? Language { get; init; }
}
