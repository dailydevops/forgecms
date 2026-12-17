namespace NetEvolve.ForgeCMS.SecurityHeaders;

/// <summary>
/// Options of the security headers. The default policy is
/// <c>default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'</c>.
/// Hosts and plugins add sources to the lists below; they cannot replace the policy. A source that is empty or contains
/// white space, a control character, <c>;</c> or <c>,</c> is ignored with a warning, so a value never adds a token or a directive.
/// A source such as <c>'unsafe-inline'</c> is a legal source and is accepted: that is the choice of the operator.
/// </summary>
public sealed class SecurityHeaderOptions
{
    /// <summary>Gets the sources added to <c>default-src</c>, in addition to <c>'self'</c>.</summary>
    public IList<string> DefaultSources { get; } = [];

    /// <summary>Gets the sources added to <c>script-src</c>, in addition to <c>'self'</c>.</summary>
    public IList<string> ScriptSources { get; } = [];

    /// <summary>Gets the sources added to <c>style-src</c>, in addition to <c>'self'</c>.</summary>
    public IList<string> StyleSources { get; } = [];

    /// <summary>Gets the sources added to <c>img-src</c>, in addition to <c>'self' data:</c>.</summary>
    public IList<string> ImageSources { get; } = [];

    /// <summary>Gets the sources of <c>font-src</c>. The directive is only sent when the list has a valid entry (then with <c>'self'</c>).</summary>
    public IList<string> FontSources { get; } = [];

    /// <summary>Gets the sources of <c>connect-src</c>. The directive is only sent when the list has a valid entry (then with <c>'self'</c>).</summary>
    public IList<string> ConnectSources { get; } = [];

    /// <summary>Gets the sources of <c>media-src</c>. The directive is only sent when the list has a valid entry (then with <c>'self'</c>).</summary>
    public IList<string> MediaSources { get; } = [];

    /// <summary>Gets the sources of <c>frame-src</c>. The directive is only sent when the list has a valid entry (then with <c>'self'</c>).</summary>
    public IList<string> FrameSources { get; } = [];

    /// <summary>Gets the sources added to <c>form-action</c>, in addition to <c>'self'</c>.</summary>
    public IList<string> FormActionSources { get; } = [];
}
