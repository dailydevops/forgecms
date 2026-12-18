namespace NetEvolve.ForgeCMS.Documents;

using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Looks up a document by its exact address. A later registration of the same address replaces the earlier one. An
/// invalid registration (address rule, reserved prefix) is an error of the host code and stops the start.
/// </summary>
internal sealed class DocumentRegistry
{
    private readonly Dictionary<string, DocumentDefinition> _documents = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string Address, string File), byte> _shadowed = new();

    public DocumentRegistry(IOptions<DocumentOptions> options, ReservedPathPolicy reserved)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(reserved);

        var errors = Validate(options.Value, reserved);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }

        foreach (var definition in options.Value.Definitions)
        {
            _documents[definition.Address] = definition;
        }
    }

    /// <summary>Gets every registered document.</summary>
    internal IReadOnlyCollection<DocumentDefinition> All => _documents.Values;

    /// <summary>Gets the document registered at exactly <paramref name="address"/> (case, slash and query count), or <see langword="null"/>.</summary>
    internal DocumentDefinition? Find(string address) => _documents.GetValueOrDefault(address);

    /// <summary>
    /// Whether an index answer leaves the address to a document: nothing is there, or only a draft, which does not count
    /// for the public.
    /// </summary>
    internal static bool IsFree(RouteResolution resolution) =>
        resolution
            is RouteNotFound
                or PageRoute { IsDraft: true }
                or PageAssetRoute { IsDraft: true }
                or RouteRedirect { IsDraft: true };

    /// <summary>Records that content hides a document; <see langword="true"/> only the first time, so the warning is logged once.</summary>
    internal bool FirstShadow(string address, string file) => _shadowed.TryAdd((address, file), 0);

    internal static List<string> Validate(DocumentOptions options, ReservedPathPolicy reserved)
    {
        var errors = new List<string>();
        foreach (var definition in options.Definitions)
        {
            var name = LogText.Clean(definition.Address);
            if (DocumentAddresses.Validate(definition.Address) is { } reason)
            {
                errors.Add($"The document address '{name}' is invalid: {reason}.");
            }
            else if (reserved.IsReserved(definition.Address))
            {
                errors.Add($"The document address '{name}' lies on a reserved prefix.");
            }

            if (definition.Slot is null || definition.CreateModel is null)
            {
                errors.Add($"The document '{name}' needs a slot and a model factory.");
            }
        }

        return errors;
    }
}
