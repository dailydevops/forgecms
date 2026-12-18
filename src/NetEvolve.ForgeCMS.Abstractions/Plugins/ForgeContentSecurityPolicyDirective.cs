namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The Content Security Policy directives a plugin may extend. <c>script-src</c>, <c>style-src</c>, <c>default-src</c> and <c>form-action</c> are not listed on purpose.</summary>
public enum ForgeContentSecurityPolicyDirective
{
    /// <summary><c>img-src</c>.</summary>
    ImageSource,

    /// <summary><c>font-src</c>.</summary>
    FontSource,

    /// <summary><c>media-src</c>.</summary>
    MediaSource,

    /// <summary><c>connect-src</c>.</summary>
    ConnectSource,

    /// <summary><c>frame-src</c>.</summary>
    FrameSource,
}
