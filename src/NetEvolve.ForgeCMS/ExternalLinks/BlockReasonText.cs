namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>The fixed text of each <see cref="BlockReason"/>.</summary>
internal static class BlockReasonText
{
    internal static string Of(BlockReason reason) =>
        reason switch
        {
            BlockReason.UserInfo => "the address contains user information",
            BlockReason.IpLiteral => "the host is an IP address",
            BlockReason.Port => "only the ports 80 and 443 are checked",
            BlockReason.Address => "the host resolves to an address that is not public",
            BlockReason.Redirect => "a redirect leads to an address that is not allowed",
            _ => "the address is not a valid web address",
        };
}
