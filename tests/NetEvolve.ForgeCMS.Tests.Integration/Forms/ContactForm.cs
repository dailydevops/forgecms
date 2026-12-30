namespace NetEvolve.ForgeCMS.Tests.Integration.Forms;

using System.ComponentModel.DataAnnotations;

/// <summary>A synthetic contact form.</summary>
public sealed class ContactForm
{
    [Required, StringLength(50)]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(10)]
    public string Message { get; set; } = string.Empty;

    [Range(18, 120)]
    public int? Age { get; set; }

    public bool Subscribe { get; set; }
}
