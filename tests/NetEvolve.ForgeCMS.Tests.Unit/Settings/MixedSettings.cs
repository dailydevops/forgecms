namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using System.ComponentModel.DataAnnotations;

/// <summary>Synthetic settings covering nullable, numeric, enumeration and unsupported members.</summary>
public sealed class MixedSettings : IValidatableObject
{
    public int? Limit { get; set; }

    public decimal Ratio { get; set; } = 1.5m;

    public byte Small { get; set; }

    public bool? Flag { get; set; }

    public SampleMode? Kind { get; set; }

    public string? Note { get; set; }

    public string Locked { get; } = "fixed";

    public string Hidden { get; private set; } = "hidden";

    public Guid Identity { get; set; }

    public string this[int index]
    {
        get => string.Empty;
        set { }
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Note == "bad")
        {
            yield return new ValidationResult("The note breaks a section rule.");
        }
    }
}
