namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>Why a link is never requested. Each reason has one fixed text; nothing from the link or from a response is part of it.</summary>
internal enum BlockReason
{
    /// <summary>Not a valid web address.</summary>
    Invalid,

    /// <summary>The address carries user information.</summary>
    UserInfo,

    /// <summary>The host is an IP address.</summary>
    IpLiteral,

    /// <summary>The effective port is neither 80 nor 443.</summary>
    Port,

    /// <summary>The host resolves to an address that is not public (decided at connect time).</summary>
    Address,

    /// <summary>A redirect leads to an address the rules do not allow.</summary>
    Redirect,
}
