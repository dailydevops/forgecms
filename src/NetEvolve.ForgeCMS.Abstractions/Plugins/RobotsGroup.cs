namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// The rules of one plugin for one crawler. The record holds data only; the core checks it when it builds the document: the user agent
/// has 1 to 64 characters from <c>A-Z a-z 0-9 . _ * -</c>. Groups of the same user agent (ignoring case) are merged into one.
/// </summary>
/// <param name="UserAgent">The user agent token, or <c>*</c> for every crawler.</param>
/// <param name="Rules">The rules, in order.</param>
public sealed record RobotsGroup(string UserAgent, IReadOnlyList<RobotsRule> Rules);
