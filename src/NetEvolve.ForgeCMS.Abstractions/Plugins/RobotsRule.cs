namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// One rule of a <c>robots.txt</c> group. The record holds data only; the core checks it when it builds the document and drops
/// (and reports) what is not valid: the path has 1 to 200 printable ASCII characters (0x21 to 0x7E), starts with <c>/</c> or <c>*</c>
/// and contains no <c>#</c>.
/// </summary>
/// <param name="Kind">Allow or disallow.</param>
/// <param name="Path">The path pattern, for example <c>/private/</c>.</param>
public sealed record RobotsRule(RobotsRuleKind Kind, string Path);
