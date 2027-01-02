namespace NetEvolve.ForgeCMS.PostgreSql.Configuration;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using Npgsql;
using NpgsqlTypes;

/// <summary>Provides the site configuration from the <c>site_settings</c> row.</summary>
public sealed partial class PostgreSqlSiteConfigurationProvider : ISiteConfigurationProvider
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger _logger;
    private readonly ReservedPrefixSet? _reserved;
    private volatile SiteConfiguration? _current;
    private string? _firstRow;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlSiteConfigurationProvider"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    /// <param name="logger">The logger, or <see langword="null"/> for none.</param>
    /// <param name="reserved">The reserved prefixes of the host, or <see langword="null"/> for the fixed ones.</param>
    public PostgreSqlSiteConfigurationProvider(
        NpgsqlDataSource dataSource,
        ILogger<PostgreSqlSiteConfigurationProvider>? logger = null,
        ReservedPrefixSet? reserved = null
    )
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
        _logger = logger ?? NullLogger<PostgreSqlSiteConfigurationProvider>.Instance;
        _reserved = reserved;
    }

    /// <summary>Gets the last valid configuration, served from memory.</summary>
    /// <exception cref="InvalidOperationException">No configuration was loaded yet.</exception>
    public SiteConfiguration Current =>
        _current ?? throw new InvalidOperationException("The site configuration has not been loaded.");

    /// <summary>Loads the row. Use at startup.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the configuration is loaded.</returns>
    /// <exception cref="PostgreSqlSiteConfigurationException">The row is missing or invalid.</exception>
    public async Task LoadAsync(CancellationToken ct) => _current = await ReadAsync(ct).ConfigureAwait(false);

    /// <summary>Reloads the row. An invalid row is logged and the last valid configuration stays.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true"/> when the new configuration was applied.</returns>
    public async Task<bool> ReloadAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            _current = await ReadAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch (PostgreSqlSiteConfigurationException ex)
        {
            LogInvalid(_logger, ex.Message, ex);
            return false;
        }
    }

    // Compared with the first row read, not the last one: something may be built from any of the reads at startup.
    internal async Task<bool> HasChangedSinceFirstReadAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return !string.Equals(_firstRow, await ReadRowAsync(ct).ConfigureAwait(false), StringComparison.Ordinal);
    }

    /// <summary>Writes the configuration to the row (insert or replace). Call <see cref="ReloadAsync"/> to apply it.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the row is written.</returns>
    public async Task SaveAsync(SiteConfiguration configuration, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(configuration);

        using var command = _dataSource.CreateCommand(
            "INSERT INTO site_settings (id, settings) VALUES (1, @settings) "
                + "ON CONFLICT (id) DO UPDATE SET settings = excluded.settings, updated_at = now()"
        );
        _ = command.Parameters.Add(
            new NpgsqlParameter("settings", NpgsqlDbType.Jsonb)
            {
                Value = SiteConfigurationJson.Serialize(configuration),
            }
        );
        _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Invalid site configuration, keeping the last valid one: {Reason}"
    )]
    private static partial void LogInvalid(ILogger logger, string reason, Exception exception);

    private async Task<SiteConfiguration> ReadAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var json = await ReadRowAsync(ct).ConfigureAwait(false)
            ?? throw new PostgreSqlSiteConfigurationException("The 'site_settings' row is missing.");
        _firstRow ??= json;
        return SiteConfigurationJson.Deserialize(json, _reserved);
    }

    private async Task<string?> ReadRowAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var command = _dataSource.CreateCommand("SELECT settings FROM site_settings WHERE id = 1");
        return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
    }
}
