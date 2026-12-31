namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using System.Reflection;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using NetEvolve.ForgeCMS.PostgreSql.Schema;
using Npgsql;
using TUnit.Core.Interfaces;

/// <summary>
/// A PostgreSQL container started through the Aspire testing API, shared by the test session. The <c>content</c> database is
/// migrated; the <c>migrations</c> database stays empty for the schema migration tests.
/// </summary>
public sealed class PostgreSqlFixture : IAsyncInitializer, IAsyncDisposable
{
    private IDistributedApplicationTestingBuilder? _builder;
    private DistributedApplication? _app;

    /// <summary>Gets the data source of the migrated <c>content</c> database.</summary>
    public NpgsqlDataSource Content { get; private set; } = null!;

    /// <summary>Gets the connection string of the <c>content</c> database, including the password.</summary>
    public string ContentConnectionString { get; private set; } = null!;

    /// <summary>Gets the data source of the empty <c>migrations</c> database.</summary>
    public NpgsqlDataSource Migrations { get; private set; } = null!;

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = timeout.Token;
        var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(entryPoint, token).ConfigureAwait(false);

        _builder = builder;

        // Only the PostgreSQL server of the AppHost and its databases are needed; the other resources never start here.
        foreach (
            var resource in builder
                .Resources.Where(r =>
                    r.Name is not "postgres" and not "content"
                    && !r.Name.StartsWith("postgres-", StringComparison.Ordinal)
                )
                .ToList()
        )
        {
            _ = builder.Resources.Remove(resource);
        }

        _ = builder.CreateResourceBuilder<PostgresServerResource>("postgres").AddDatabase("migrations");

        _app = await builder.BuildAsync(token).ConfigureAwait(false);
        await _app.StartAsync(token).ConfigureAwait(false);
        _ = await _app.ResourceNotifications.WaitForResourceHealthyAsync("content", token).ConfigureAwait(false);
        _ = await _app.ResourceNotifications.WaitForResourceHealthyAsync("migrations", token).ConfigureAwait(false);

        ContentConnectionString = (await _app.GetConnectionStringAsync("content", token).ConfigureAwait(false))!;
        Content = NpgsqlDataSource.Create(ContentConnectionString);
        Migrations = NpgsqlDataSource.Create(
            (await _app.GetConnectionStringAsync("migrations", token).ConfigureAwait(false))!
        );
        _ = await PostgreSqlSchema.MigrateAsync(Content, token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Content is not null)
        {
            await Content.DisposeAsync().ConfigureAwait(false);
        }

        if (Migrations is not null)
        {
            await Migrations.DisposeAsync().ConfigureAwait(false);
        }

        if (_app is not null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
        }

        if (_builder is not null)
        {
            await _builder.DisposeAsync().ConfigureAwait(false);
        }
    }
}
