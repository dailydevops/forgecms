namespace ForgeSiteProject;

using System.ComponentModel.DataAnnotations;

/// <summary>The contact form. Properties are bound by name and validated with DataAnnotations.</summary>
public sealed class ContactForm
{
    /// <summary>Gets or sets the name of the sender.</summary>
    [Required]
    [StringLength(80)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the e-mail address of the sender.</summary>
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    /// <summary>Gets or sets the message.</summary>
    [Required]
    [MinLength(10)]
    public string Message { get; set; } = string.Empty;
}
