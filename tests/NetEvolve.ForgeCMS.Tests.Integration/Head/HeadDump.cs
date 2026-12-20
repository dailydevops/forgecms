namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Writes every member of a head model as one line of plain text, so a test compares a whole head at once.</summary>
internal static class HeadDump
{
    internal static string Show(HeadModel head)
    {
        ArgumentNullException.ThrowIfNull(head);
        return string.Join(
            '\n',
            $"Title={head.Title}",
            $"Site={head.SiteName}",
            $"Lang={head.Language}",
            $"Kind={head.Kind}",
            $"Url={head.Url}",
            $"Canonical={head.CanonicalUrl}",
            $"Image={head.Image}",
            $"Desc={head.Description}",
            $"Published={Date(head.Published)}",
            $"Modified={Date(head.Modified)}",
            $"Draft={head.IsDraft}",
            $"Authors={string.Join(';', head.Authors)}",
            $"Crumbs={string.Join(';', head.Breadcrumbs.Select(c => $"{c.Title}|{c.Url}"))}",
            $"Feeds={string.Join(';', head.Feeds.Select(f => $"{f.Format}|{f.Url}|{f.Title}"))}",
            $"Alternates={string.Join(';', head.Alternates.Select(a => $"{a.Language}|{a.Url}"))}"
        );
    }

    private static string Date(DateTimeOffset? value) =>
        value?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) ?? string.Empty;
}
