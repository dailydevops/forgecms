namespace NetEvolve.ForgeCMS.Forms;

using System.Globalization;
using Microsoft.AspNetCore.DataProtection;

/// <summary>
/// The signed form token: the form name, the time the form was rendered and the address of the page, protected with the
/// data protection key ring. It carries the timestamp for the minimum fill time and the page the form belongs to, so a
/// failed validation can render that page again and a success can redirect to it; nothing in it comes from the request body.
/// </summary>
internal sealed class FormToken(IDataProtectionProvider provider, TimeProvider time)
{
    private readonly IDataProtector _protector = provider.CreateProtector("NetEvolve.ForgeCMS.Forms.Token.v1");

    internal string Create(string form, string page) =>
        _protector.Protect($"{form}|{time.GetUtcNow().UtcTicks.ToString(CultureInfo.InvariantCulture)}|{page}");

    /// <summary>Reads a token; <see langword="false"/> when it is forged, damaged, for another form or from the future.</summary>
    internal bool TryRead(string? token, string form, out DateTimeOffset issued, out string page)
    {
        issued = default;
        page = string.Empty;
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        try
        {
            var parts = _protector.Unprotect(token).Split('|', 3);
            if (
                parts is not [var name, var ticks, var path]
                || name != form
                || !long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || value > time.GetUtcNow().UtcTicks
                || !IsLocalPath(path)
            )
            {
                return false;
            }

            issued = new DateTimeOffset(value, TimeSpan.Zero);
            page = path;
            return true;
        }
        catch (Exception ex)
            when (ex is System.Security.Cryptography.CryptographicException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    // A site-relative path only: never a scheme, a host or a backslash that a browser reads as a host.
    private static bool IsLocalPath(string path) =>
        path.Length > 0
        && path[0] == '/'
        && !path.StartsWith("//", StringComparison.Ordinal)
        && !path.Any(static c => c == '\\' || char.IsControl(c));
}
