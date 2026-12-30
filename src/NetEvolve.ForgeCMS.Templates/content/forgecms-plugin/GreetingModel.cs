namespace ForgePluginProject;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Bound from <c>::greeting{name="Ada"}</c>.</summary>
/// <param name="Name">The name as written by the author. It is untrusted text: Razor encodes it.</param>
public sealed record GreetingModel(string Name) : ForgeModel
{
    /// <summary>Gets the page language as a BCP 47 tag, or <see langword="null"/> for English. The host sets it.</summary>
    public string? Language { get; init; }
}
