namespace NetEvolve.ForgeCMS;

/// <summary>Options of the ForgeCMS core.</summary>
public sealed class ForgeCmsOptions
{
    /// <summary>Gets or sets a value indicating whether raw HTML in Markdown is escaped instead of rendered. The default is <see langword="false"/>.</summary>
    public bool DisableHtml { get; set; }
}
