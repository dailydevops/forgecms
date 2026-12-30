namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Bound from <c>::github{repo="owner/name"}</c>.</summary>
/// <param name="Repo">The repository name as written by the author; never used to fetch anything.</param>
public sealed record GitHubModel(string Repo) : ForgeModel
{
    /// <summary>Gets the page language as a BCP 47 tag (for example <c>de-AT</c>) for the visitor texts, or <see langword="null"/> for English.</summary>
    public string? Language { get; init; }
}
