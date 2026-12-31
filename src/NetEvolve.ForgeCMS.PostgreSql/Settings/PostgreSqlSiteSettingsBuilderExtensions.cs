namespace NetEvolve.ForgeCMS.PostgreSql.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using Npgsql;

/// <summary>Registration of the PostgreSQL site settings store on the ForgeCMS builder.</summary>
public static class PostgreSqlSiteSettingsBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="PostgreSqlSiteSettingsStore"/> as a singleton and as <see cref="ISiteSettingsStore"/>, replacing the
    /// default in-memory store. It needs a registered <see cref="NpgsqlDataSource"/>; the database is not migrated here.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlSiteSettingsStore(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        services.TryAddSingleton(sp => new PostgreSqlSiteSettingsStore(sp.GetRequiredService<NpgsqlDataSource>()));
        _ = services.Replace(
            ServiceDescriptor.Singleton<ISiteSettingsStore>(sp => sp.GetRequiredService<PostgreSqlSiteSettingsStore>())
        );
        return builder;
    }
}
