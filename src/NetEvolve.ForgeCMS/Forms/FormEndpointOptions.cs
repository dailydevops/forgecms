namespace NetEvolve.ForgeCMS.Forms;

/// <summary>The registered forms and the limits of the form endpoint.</summary>
// ponytail: internal, so the limits are not host-configurable yet; make it public when operators need to tune them.
internal sealed class FormEndpointOptions
{
    /// <summary>Gets the registered forms by name; the last registration of a name wins.</summary>
    internal Dictionary<string, FormRegistration> Forms { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the submissions one address may send per <see cref="Window"/>.</summary>
    internal int PermitLimit { get; set; } = 5;

    /// <summary>Gets or sets the length of the rate limit window.</summary>
    internal TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets or sets the largest accepted request body.</summary>
    internal int MaxBodyBytes { get; set; } = 32 * 1024;

    /// <summary>Gets or sets the shortest time between rendering a form and submitting it; faster submissions are dropped.</summary>
    internal TimeSpan MinFillTime { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Gets or sets how long a rendered form can be submitted.</summary>
    internal TimeSpan MaxAge { get; set; } = TimeSpan.FromHours(24);
}
