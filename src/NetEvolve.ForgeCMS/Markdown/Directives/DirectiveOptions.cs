namespace NetEvolve.ForgeCMS.Markdown.Directives;

/// <summary>Collects directive registrations before the registry is built; the last registration of a name wins.</summary>
internal sealed class DirectiveOptions
{
    internal Dictionary<string, DirectiveRegistration> Registrations { get; } = new(StringComparer.Ordinal);
}
