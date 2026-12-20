namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The kind of a <see cref="RobotsRule"/>.</summary>
public enum RobotsRuleKind
{
    /// <summary>Crawlers may fetch addresses that match the path (<c>Allow:</c>).</summary>
    Allow,

    /// <summary>Crawlers must not fetch addresses that match the path (<c>Disallow:</c>).</summary>
    Disallow,
}
