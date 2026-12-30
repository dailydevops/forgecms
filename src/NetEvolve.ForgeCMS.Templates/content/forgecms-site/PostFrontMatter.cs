namespace ForgeSiteProject;

using System.ComponentModel.DataAnnotations;

/// <summary>The front matter of a post. A post that breaks a rule is reported in the diagnostics.</summary>
public sealed class PostFrontMatter
{
    /// <summary>Gets or sets the title.</summary>
    [Required]
    [StringLength(120)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the summary shown in the post list.</summary>
    [StringLength(300)]
    public string? Summary { get; set; }
}
