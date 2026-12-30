namespace NetEvolve.ForgeCMS.Migration;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>The stores registered for migration; creates each store on first use.</summary>
internal sealed class MigrationStoreRegistry
{
    private readonly Dictionary<(MigrationStoreKind Kind, string Name), Lazy<object>> _stores = [];

    internal IReadOnlyList<MigrationStoreDescriptor> Descriptors { get; }

    public MigrationStoreRegistry(IEnumerable<MigrationStoreRegistration> registrations, IServiceProvider services)
    {
        var all = registrations.ToList();
        var errors = Validate(all);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(' ', errors));
        }

        Descriptors = [.. all.Select(r => r.Descriptor)];
        foreach (var registration in all)
        {
            var factory = registration.Factory;
            _stores[(registration.Descriptor.Kind, registration.Descriptor.Name)] = new Lazy<object>(() =>
                factory(services)
            );
        }
    }

    /// <summary>Returns one message per name that is registered twice for one kind.</summary>
    internal static IReadOnlyList<string> Validate(IEnumerable<MigrationStoreRegistration> registrations) =>
        [
            .. registrations
                .GroupBy(r => (r.Descriptor.Kind, r.Descriptor.Name))
                .Where(g => g.Count() > 1)
                .Select(g =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The {g.Key.Kind} migration store name '{g.Key.Name}' is registered {g.Count()} times; names must be unique per kind."
                    )
                ),
        ];

    internal T Resolve<T>(string name, MigrationStoreKind kind, string parameterName)
        where T : class =>
        _stores.TryGetValue((kind, name), out var store)
            ? (T)store.Value
            : throw new UnknownMigrationStoreException(name, kind, parameterName);
}
