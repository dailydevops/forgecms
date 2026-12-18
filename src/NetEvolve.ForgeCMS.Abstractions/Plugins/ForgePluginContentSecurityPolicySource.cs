namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A validated Content Security Policy source a plugin adds.</summary>
/// <param name="Directive">The directive.</param>
/// <param name="Source">The normalized origin, <c>https://host</c> or <c>https://host:port</c>.</param>
public sealed record ForgePluginContentSecurityPolicySource(
    ForgeContentSecurityPolicyDirective Directive,
    string Source
);
