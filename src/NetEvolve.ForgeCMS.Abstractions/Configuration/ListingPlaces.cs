namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>The places where a collection is linked. Combine values to link a collection in several places.</summary>
[Flags]
public enum ListingPlaces
{
    /// <summary>The collection is linked nowhere.</summary>
    None = 0,

    /// <summary>The collection is linked in the header.</summary>
    Header = 1,

    /// <summary>The collection is linked in the footer.</summary>
    Footer = 2,

    /// <summary>The collection is linked in the sidebar.</summary>
    Sidebar = 4,
}
