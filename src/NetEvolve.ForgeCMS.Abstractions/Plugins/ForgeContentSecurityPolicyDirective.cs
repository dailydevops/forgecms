namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The Content Security Policy directives a plugin may extend. <c>style-src</c>, <c>default-src</c> and <c>form-action</c> are not listed on purpose. <see cref="ScriptSource"/> lets a plugin name an exact https origin whose code then runs on every page of the site, including the admin.</summary>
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

    /// <summary><c>script-src</c>. The origin's code runs on every page, including the admin; there is no subresource integrity check.</summary>
    ScriptSource,
}
