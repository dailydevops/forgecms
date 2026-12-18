namespace NetEvolve.ForgeCMS.Documents;

/// <summary>The registered documents. Internal: hosts and plugins cannot open addresses.</summary>
internal sealed class DocumentOptions
{
    internal IList<DocumentDefinition> Definitions { get; } = [];
}
