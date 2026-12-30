namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.ContentTypes;

using System.ComponentModel.DataAnnotations;

/// <summary>A synthetic content type for the form tests.</summary>
public sealed class FormProduct
{
    [Required]
    [Display(Name = "Article number")]
    public string? Sku { get; set; }

    public int Stock { get; set; }

    public bool Featured { get; set; }

    public DateOnly? Released { get; set; }

    public FormLevel Priority { get; set; }
}
