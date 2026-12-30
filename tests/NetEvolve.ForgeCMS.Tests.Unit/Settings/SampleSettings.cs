namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using System.ComponentModel.DataAnnotations;

/// <summary>Synthetic settings with attribute and cross-field validation.</summary>
public sealed class SampleSettings : IValidatableObject
{
    [Required]
    [StringLength(10)]
    [Display(Name = "Site label")]
    public string Title { get; set; } = "";

    [Range(1, 10)]
    public int Count { get; set; } = 3;

    public bool Enabled { get; set; }

    public SampleMode Mode { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && Count > 5)
        {
            yield return new ValidationResult("Enabled settings allow at most 5 items.", [nameof(Enabled)]);
        }
    }
}
