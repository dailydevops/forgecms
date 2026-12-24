namespace NetEvolve.ForgeCMS.Robots;

/// <summary>Options of the <c>/robots.txt</c> document; see <see cref="ForgeCmsOptions.Robots"/>.</summary>
public sealed class RobotsOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether the core serves <c>/robots.txt</c>. The default is <see langword="true"/>. When
    /// <see langword="false"/> there is no document: the address answers 404 (unless content or a static file lies there), plugins' rules are
    /// not read and the static export writes no file. The value is read when the host starts.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
