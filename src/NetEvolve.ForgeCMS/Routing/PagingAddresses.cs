namespace NetEvolve.ForgeCMS.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>Builds the page addresses of an overview from the paging style of its collection.</summary>
internal static class PagingAddresses
{
    /// <summary>Gets the encoded, site-relative address of a page; page 1 is the overview address itself.</summary>
    internal static string Page(PagingStyle style, string segment, string overviewAddress, int page)
    {
        var address = AddressEncoder.Path(overviewAddress);
        if (page == 1)
        {
            return address;
        }

        return style == PagingStyle.Query
            ? $"{address}?{QueryParameter}={page}"
            : $"{(address == "/" ? string.Empty : address)}/{Uri.EscapeDataString(segment)}/{page}";
    }

    /// <summary>The name of the paging parameter of <see cref="PagingStyle.Query"/>.</summary>
    internal const string QueryParameter = "page";
}
