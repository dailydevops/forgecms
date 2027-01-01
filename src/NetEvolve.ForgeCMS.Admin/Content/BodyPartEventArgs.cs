namespace NetEvolve.ForgeCMS.Admin.Content;

/// <summary>One part of a body that is too large for a single circuit message (sent by <c>body.js</c>).</summary>
public sealed class BodyPartEventArgs : EventArgs
{
    /// <summary>Gets or sets a value indicating whether this is the first part; earlier unfinished parts are dropped.</summary>
    public bool First { get; set; }

    /// <summary>Gets or sets a value indicating whether the body is complete with this part.</summary>
    public bool Last { get; set; }

    /// <summary>Gets or sets the text of the part.</summary>
    public string? Text { get; set; }
}
