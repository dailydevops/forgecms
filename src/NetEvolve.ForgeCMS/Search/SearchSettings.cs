namespace NetEvolve.ForgeCMS.Search;

using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The search page settings as read when the host starts.</summary>
internal sealed class SearchSettings(IOptions<ForgeCmsOptions> options, IForgeTemplateResolver templates)
{
    private readonly ConcurrentDictionary<string, byte> _shadowed = new(StringComparer.Ordinal);

    /// <summary>Gets the address of the search page.</summary>
    internal string Address { get; } = options.Value.Search.Address;

    /// <summary>Gets a value indicating whether the search is switched on.</summary>
    internal bool Enabled { get; } = options.Value.Search.Enabled;

    /// <summary>Gets a value indicating whether the search is on and the theme or a plugin renders the results.</summary>
    internal bool IsAvailable => Enabled && templates.Resolve(typeof(SearchResults)) is not null;

    /// <summary>Records that content hides the search page; <see langword="true"/> only the first time for a file.</summary>
    internal bool FirstShadow(string file) => _shadowed.TryAdd(file, 0);
}
