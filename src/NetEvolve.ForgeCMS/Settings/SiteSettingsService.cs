namespace NetEvolve.ForgeCMS.Settings;

using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.Pulse.Extensibility;

// ponytail: binds flat settings types only (text, number, boolean, enumeration); nested objects and lists are ignored, add when a plugin needs them.
internal sealed partial class SiteSettingsService(
    IEnumerable<SiteSettingsRegistration> registrations,
    ISiteSettingsStore store,
    IServiceProvider services,
    ILogger<SiteSettingsService> logger,
    ISiteConfigurationProvider? configuration = null
) : ISiteSettings
{
    private sealed class NoValue;

    private static readonly NoValue Unset = new();

    private sealed record Member(PropertyInfo Property, SettingsFieldKind Kind, Type Target, bool Nullable);

    private static readonly Type[] NumberTypes =
    [
        typeof(byte),
        typeof(sbyte),
        typeof(short),
        typeof(ushort),
        typeof(int),
        typeof(uint),
        typeof(long),
        typeof(ulong),
        typeof(float),
        typeof(double),
        typeof(decimal),
    ];

    private int _version;
    private int _missingProviderLogged;

    /// <summary>Gets the host defaults of <paramref name="type"/> (the instance the host registered), or a new instance.</summary>
    internal object DefaultsFor(Type type) => services.GetService(type) ?? Activator.CreateInstance(type)!;

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "No ISiteConfigurationProvider is registered, settings sections use the host defaults and the stored values only."
    )]
    private partial void LogNoConfigurationProvider();

    public IReadOnlyList<SiteSettingsRegistration> Sections { get; } = [.. registrations];

    /// <summary>Gets a counter that changes with every <see cref="Invalidate"/>; caches use it to drop their value.</summary>
    internal int Version => Volatile.Read(ref _version);

    /// <summary>
    /// Makes the caches read the store again. Called after a save through this service and, before cached pages are cleared,
    /// for every configuration change, which includes a save replayed from another instance.
    /// </summary>
    internal void Invalidate() => _ = Interlocked.Increment(ref _version);

    /// <summary>Gets the last valid site configuration; <see langword="null"/> without a provider.</summary>
    internal SiteConfiguration? Configuration => configuration?.Current;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The stored section '{Section}' cannot be read, the last valid site configuration is used."
    )]
    private partial void LogUnreadableStore(Exception exception, string section);

    /// <summary>
    /// Binds the stored values of the section of <paramref name="type"/> over a copy of <paramref name="defaults"/>. Returns the
    /// instance, or <see langword="null"/> with the reason when the stored values are invalid. When the store cannot be read,
    /// the section of the last valid site configuration is bound instead.
    /// </summary>
    internal async ValueTask<(object? Value, string? Error)> ResolveAsync(
        Type type,
        object defaults,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var registration = Sections.FirstOrDefault(r => r.SettingsType == type);
        if (registration is null)
        {
            return (null, $"{type.Name} is not registered with AddSiteSettings.");
        }

        Dictionary<string, object?> raw;
        try
        {
            raw = await LoadAsync(registration.Section, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && configuration is not null)
        {
            LogUnreadableStore(ex, registration.Section);
            raw = Values(ConfiguredSection(registration.Section));
        }

        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var instance = Bind(type, raw, errors, defaults);
        if (errors.Count == 0)
        {
            Validate(instance, errors);
        }

        return errors.Count == 0
            ? (instance, null)
            : (null, string.Join(" ", errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}"))));
    }

    public async ValueTask<T> GetAsync<T>(CancellationToken cancellationToken = default)
        where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        var registration = Sections.FirstOrDefault(r => r.SettingsType == typeof(T))
            ?? throw new InvalidOperationException($"{typeof(T).Name} is not registered with AddSiteSettings.");
        var raw = await LoadAsync(registration.Section, cancellationToken).ConfigureAwait(false);
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var instance = Bind(registration.SettingsType, raw, errors, DefaultsFor(registration.SettingsType));
        if (errors.Count == 0)
        {
            Validate(instance, errors);
        }

        if (errors.Count > 0)
        {
            var messages = errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}"));
            throw new InvalidOperationException(
                $"The settings section '{registration.Section}' is invalid. {string.Join(" ", messages)}"
            );
        }

        return (T)instance;
    }

    public async ValueTask<IReadOnlyList<SettingsField>?> GetFieldsAsync(
        string section,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(section);
        cancellationToken.ThrowIfCancellationRequested();
        var registration = Find(section);
        if (registration is null)
        {
            return null;
        }

        var raw = await LoadAsync(section, cancellationToken).ConfigureAwait(false);
        var defaults = DefaultsFor(registration.SettingsType);
        var fields = new List<SettingsField>();
        foreach (var member in Members(registration.SettingsType))
        {
            var name = member.Property.Name;
            var text =
                FindKey(raw, name) is { } key && TryText(raw[key], out var stored)
                    ? stored
                    : Format(member.Property.GetValue(defaults));
            if (member.Kind == SettingsFieldKind.Boolean && bool.TryParse(text, out var flag))
            {
                text = flag ? "true" : "false";
            }

            var label = member.Property.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? name;
            fields.Add(new SettingsField(name, label, member.Kind, text ?? string.Empty));
        }

        return fields;
    }

    public ValueTask<SettingsValidationResult> SaveAsync(
        string section,
        IReadOnlyDictionary<string, string?> input,
        CancellationToken cancellationToken = default
    ) => SaveAsync(section, input, null, cancellationToken);

    public async ValueTask<SettingsValidationResult> SaveAsync(
        string section,
        IReadOnlyDictionary<string, string?> input,
        CmsActor? actor,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var registration = Find(section)
            ?? throw new ArgumentException($"The section '{section}' is not registered.", nameof(section));

        var raw = await LoadAsync(section, cancellationToken).ConfigureAwait(false);
        // Start from what is stored (conversion problems of old values are not the input's fault), then apply the input.
        var instance = Bind(registration.SettingsType, raw, [], DefaultsFor(registration.SettingsType));
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var written = new List<Member>();
        foreach (var member in Members(registration.SettingsType))
        {
            if (!input.TryGetValue(member.Property.Name, out var text))
            {
                continue;
            }

            if (TryConvert(member, text, out var value, out var error))
            {
                if (value is not NoValue)
                {
                    member.Property.SetValue(instance, value);
                }

                written.Add(member);
            }
            else
            {
                Add(errors, member.Property.Name, error!);
            }
        }

        if (errors.Count == 0)
        {
            Validate(instance, errors);
        }

        if (errors.Count > 0)
        {
            return new SettingsValidationResult(
                errors.ToDictionary(e => e.Key, e => (IReadOnlyList<string>)e.Value, StringComparer.Ordinal)
            );
        }

        // Keys no member knows stay as they are; only the keys of the input change.
        foreach (var member in written)
        {
            var name = member.Property.Name;
            var value = member.Property.GetValue(instance);
            raw[FindKey(raw, name) ?? name] = value is Enum ? value.ToString() : value;
        }

        await store.WriteAsync(section, raw, cancellationToken).ConfigureAwait(false);
        Invalidate();
        await PublishSavedAsync(section, actor, CancellationToken.None).ConfigureAwait(false);
        return SettingsValidationResult.Success;
    }

    // Rendered pages show settings, so a save is a configuration change. The values are already stored: neither a cancelled
    // caller (hence CancellationToken.None) nor a failing handler may leave old pages behind or report the save as failed.
    private async Task PublishSavedAsync(string section, CmsActor? actor, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                if (scope.ServiceProvider.GetService<IMediator>() is { } mediator)
                {
                    await mediator
                        .PublishAsync(
                            new SiteConfigurationChanged { Kind = ChangeKind.Updated, SubjectId = actor?.SubjectId },
                            ct
                        )
                        .ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            LogPublishFailure(logger, ex, section);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The section '{Section}' is saved, but the change could not be published; cached pages may be outdated."
    )]
    private static partial void LogPublishFailure(ILogger logger, Exception exception, string section);

    private SiteSettingsRegistration? Find(string section) =>
        Sections.FirstOrDefault(r => string.Equals(r.Section, section, StringComparison.Ordinal));

    private async ValueTask<Dictionary<string, object?>> LoadAsync(string section, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var stored = await store.ReadAsync(section, ct).ConfigureAwait(false);
        return Values(stored ?? ConfiguredSection(section));
    }

    private static Dictionary<string, object?> Values(object? source)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        switch (source)
        {
            case IReadOnlyDictionary<string, object?> typed:
                foreach (var pair in typed)
                {
                    result[pair.Key] = pair.Value;
                }

                break;
            case IDictionary untyped:
                foreach (DictionaryEntry entry in untyped)
                {
                    if (entry.Key.ToString() is { } key)
                    {
                        result[key] = entry.Value;
                    }
                }

                break;
        }

        return result;
    }

    private object? ConfiguredSection(string section)
    {
        if (configuration is null)
        {
            if (Interlocked.Exchange(ref _missingProviderLogged, 1) == 0)
            {
                LogNoConfigurationProvider();
            }

            return null;
        }

        return configuration.Current.Sections.TryGetValue(section, out var o) ? o : null;
    }

    private static string Normalize(string key) =>
        key.Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();

    private static string? FindKey(Dictionary<string, object?> raw, string name)
    {
        var wanted = Normalize(name);
        return raw.Keys.FirstOrDefault(k => Normalize(k) == wanted);
    }

    private static IEnumerable<Member> Members(Type type)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (
                property.GetMethod is not { IsPublic: true }
                || property.SetMethod is not { IsPublic: true }
                || property.GetIndexParameters().Length > 0
            )
            {
                continue;
            }

            var underlying = Nullable.GetUnderlyingType(property.PropertyType);
            var target = underlying ?? property.PropertyType;
            var kind = target switch
            {
                _ when target == typeof(bool) => SettingsFieldKind.Boolean,
                _ when Array.IndexOf(NumberTypes, target) >= 0 => SettingsFieldKind.Number,
                _ when target == typeof(string) || target.IsEnum => SettingsFieldKind.Text,
                _ => (SettingsFieldKind?)null,
            };
            if (kind is { } k)
            {
                yield return new Member(property, k, target, underlying is not null || !target.IsValueType);
            }
        }
    }

    private static object Bind(
        Type type,
        Dictionary<string, object?> raw,
        Dictionary<string, List<string>> errors,
        object? defaults = null
    )
    {
        var instance = Activator.CreateInstance(type)!;
        if (defaults is not null)
        {
            // Copies every public read-write property, so values of types the binder does not handle (for example addresses) stay.
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property is { CanRead: true, CanWrite: true } && property.GetIndexParameters().Length == 0)
                {
                    property.SetValue(instance, property.GetValue(defaults));
                }
            }
        }

        foreach (var member in Members(type))
        {
            var name = member.Property.Name;
            if (FindKey(raw, name) is not { } key)
            {
                continue;
            }

            if (!TryText(raw[key], out var text))
            {
                Add(errors, name, "A single value is expected.");
            }
            else if (!TryConvert(member, text, out var value, out var error))
            {
                Add(errors, name, error!);
            }
            else if (value is not NoValue)
            {
                member.Property.SetValue(instance, value);
            }
        }

        return instance;
    }

    private static bool TryText(object? value, out string? text)
    {
        text = null;
        switch (value)
        {
            case null:
                return true;
            case string s:
                text = s;
                return true;
            case bool b:
                text = b ? "true" : "false";
                return true;
            case IFormattable f:
                text = f.ToString(null, CultureInfo.InvariantCulture);
                return true;
            case IEnumerable:
                return false;
            default:
                text = value.ToString();
                return true;
        }
    }

    private static string? Format(object? value) => TryText(value, out var text) ? text : null;

    // An empty text keeps the default of a non-nullable value; it is not an error.
    private static bool TryConvert(Member member, string? text, out object? value, out string? error)
    {
        value = null;
        error = null;
        if (member.Target == typeof(string))
        {
            value = text;
            return true;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            value = member.Nullable ? null : Unset;
            return true;
        }

        text = text.Trim();
        bool ok;
        if (member.Target == typeof(bool))
        {
            ok = bool.TryParse(text, out var b);
            value = b;
        }
        else if (member.Target.IsEnum)
        {
            ok = Enum.TryParse(member.Target, text, true, out var e) && Enum.IsDefined(member.Target, e!);
            value = e;
        }
        else
        {
            try
            {
                value = Convert.ChangeType(text, member.Target, CultureInfo.InvariantCulture);
                ok = true;
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                ok = false;
            }
        }

        if (!ok)
        {
            value = null;
            error = $"'{text}' is not a valid value.";
        }

        return ok;
    }

    private static void Validate(object instance, Dictionary<string, List<string>> errors)
    {
        var results = new List<ValidationResult>();
        _ = Validator.TryValidateObject(
            instance,
            new ValidationContext(instance),
            results,
            validateAllProperties: true
        );
        foreach (var result in results)
        {
            var message = result.ErrorMessage ?? "The value is not valid.";
            var names = result.MemberNames.Any() ? result.MemberNames : [SettingsValidationResult.SectionKey];
            foreach (var name in names)
            {
                Add(errors, name, message);
            }
        }
    }

    private static void Add(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var list))
        {
            errors[field] = list = [];
        }

        list.Add(message);
    }
}
