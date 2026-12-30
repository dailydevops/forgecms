namespace NetEvolve.ForgeCMS.Forms;

/// <summary>The names of the reserved fields; they contain a hyphen or start with underscores, which no form property can.</summary>
internal static class FormFields
{
    internal const string Antiforgery = "__RequestVerificationToken";
    internal const string Timestamp = "forge-form";
    internal const string Honeypot = "forge-website";
    internal const string SentQuery = "form-sent";
    internal const string Route = "/_forgecms/forms/";
}
