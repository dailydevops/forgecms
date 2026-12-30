namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using System.ComponentModel.DataAnnotations;

/// <summary>Synthetic settings whose validation always reports a section-level message.</summary>
public sealed class RuleSettings : IValidatableObject
{
    public string Name { get; set; } = "x";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        yield return new ValidationResult("The section rule is broken.");
    }
}
