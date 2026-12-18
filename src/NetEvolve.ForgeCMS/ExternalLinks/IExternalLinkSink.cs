namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>Receives the external links of published content when the internal link pass has finished.</summary>
internal interface IExternalLinkSink
{
    /// <summary>Replaces the links to check; called once at the end of every internal pass, also with an empty list.</summary>
    void Update(IReadOnlyList<ExternalLinkOccurrence> links);
}
