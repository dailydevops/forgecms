namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

/// <summary>Synthetic settings type that is never registered with AddSiteSettings.</summary>
public sealed class UnregisteredSettings
{
    public string Name { get; set; } = "default";
}
