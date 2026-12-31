namespace NetEvolve.ForgeCMS.PostgreSql.Settings;

using System.Text.Json;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using Npgsql;
using NpgsqlTypes;

/// <summary>
/// Stores the typed site settings in the <c>site_settings_section</c> table, one jsonb object per section. A write replaces the
/// section in one statement, so concurrent writers end with the last writer's values.
/// </summary>
public sealed class PostgreSqlSiteSettingsStore : ISiteSettingsStore
{
    /// <summary>The maximum length of a section key.</summary>
    public const int MaxSectionLength = 200;

    private readonly NpgsqlDataSource _dataSource;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlSiteSettingsStore"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    public PostgreSqlSiteSettingsStore(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyDictionary<string, object?>?> ReadAsync(
        string section,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateSection(section);

        using var command = _dataSource.CreateCommand("SELECT payload FROM site_settings_section WHERE section = $1");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = section });
        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not string json)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document
            .RootElement.EnumerateObject()
            .ToDictionary(p => p.Name, p => PostgreSqlContentStore.ToObject(p.Value), StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public async ValueTask WriteAsync(
        string section,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateSection(section);
        ArgumentNullException.ThrowIfNull(values);

        using var command = _dataSource.CreateCommand(
            "INSERT INTO site_settings_section (section, payload) VALUES ($1, $2) "
                + "ON CONFLICT (section) DO UPDATE SET payload = excluded.payload, updated_at = now()"
        );
        _ = command.Parameters.Add(new NpgsqlParameter { Value = section });
        _ = command.Parameters.Add(
            new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(values) }
        );
        _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void ValidateSection(string section)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        if (section.Length > MaxSectionLength)
        {
            throw new ArgumentException(
                $"The section key is longer than {MaxSectionLength} characters.",
                nameof(section)
            );
        }
    }
}
