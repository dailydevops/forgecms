namespace ForgeSiteProject;

using System.ComponentModel.DataAnnotations;

/// <summary>The settings section <c>footer</c>: values come from <c>forgecms.yaml</c> or the admin.</summary>
public sealed class FooterSettings
{
    /// <summary>Gets or sets the note shown in the page footer.</summary>
    [StringLength(200)]
    public string Note { get; set; } = "Built with ForgeCMS.";
}
