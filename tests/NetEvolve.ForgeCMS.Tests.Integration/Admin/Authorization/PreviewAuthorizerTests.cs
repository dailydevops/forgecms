namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Admin.Authorization;

public class PreviewAuthorizerTests
{
    private static ServiceProvider Build(
        Action<ForgeCmsAdminOptions>? configure,
        Action<IServiceCollection>? extra = null,
        ILoggerProvider? logs = null,
        bool addAuthorization = true
    )
    {
        var services = new ServiceCollection();
        _ = services.AddLogging(b =>
        {
            if (logs is not null)
            {
                _ = b.AddProvider(logs);
            }
        });
        if (addAuthorization)
        {
            _ = services.AddAuthorization();
        }
        // Registers the admin; the options are validated only on start, which a plain provider does not run.
        _ = services.AddForgeCmsAdmin(configure ?? (_ => { }));
        extra?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static DefaultHttpContext Context(IServiceProvider services, string? role, bool authenticated = true)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        if (role is not null)
        {
            context.User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("role", role)], authenticated ? "Test" : null)
            );
        }
        return context;
    }

    private static ValueTask<bool> Ask(ServiceProvider provider, HttpContext context, CancellationToken ct) =>
        provider.GetRequiredService<IPreviewAuthorizer>().MayPreviewAsync(context, ct);

    [Test]
    public async Task Permitted_AnswersYes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert.That(await Ask(provider, Context(provider, AdminHost.RequiredRole), ct)).IsTrue();
    }

    [Test]
    public async Task Anonymous_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert.That(await Ask(provider, Context(provider, null), ct)).IsFalse();
    }

    [Test]
    public async Task AuthenticatedButNotPermitted_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert.That(await Ask(provider, Context(provider, "reader"), ct)).IsFalse();
    }

    [Test]
    public async Task ClaimsWithoutAuthenticationType_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert
            .That(await Ask(provider, Context(provider, AdminHost.RequiredRole, authenticated: false), ct))
            .IsFalse();
    }

    [Test]
    public async Task MissingPolicy_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(null);
        _ = await Assert.That(await Ask(provider, Context(provider, AdminHost.RequiredRole), ct)).IsFalse();
    }

    [Test]
    public async Task MissingAuthenticationScheme_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // No scheme is registered, so nothing ever authenticates the request.
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert.That(await Ask(provider, new DefaultHttpContext { RequestServices = provider }, ct)).IsFalse();
    }

    [Test]
    public async Task MissingAuthorizationService_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        var context = Context(provider, AdminHost.RequiredRole);
        context.RequestServices = new ServiceCollection().BuildServiceProvider();
        _ = await Assert.That(await Ask(provider, context, ct)).IsFalse();
    }

    [Test]
    public async Task NullRequestServices_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        var context = Context(provider, AdminHost.RequiredRole);
        context.RequestServices = null!;
        _ = await Assert.That(await Ask(provider, context, ct)).IsFalse();
    }

    [Test]
    public async Task NullContext_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert.That(await Ask(provider, null!, ct)).IsFalse();
    }

    [Test]
    public async Task NullUser_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        var context = new DefaultHttpContext { RequestServices = provider, User = null! };
        _ = await Assert.That(await Ask(provider, context, ct)).IsFalse();
    }

    [Test]
    public async Task ThrowingAuthorizationService_AnswersNoAndLogsOnceWithoutRequestData(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var logs = new ListLoggerProvider();
        await using var provider = Build(
            AdminHost.RequireAdminRole,
            s => _ = s.AddSingleton<IAuthorizationService>(new ThrowingAuthorizationService()),
            logs
        );
        var context = Context(provider, AdminHost.RequiredRole);
        context.Request.Path = "/secret-draft";
        context.Request.QueryString = new QueryString("?token=abc");

        _ = await Assert.That(await Ask(provider, context, ct)).IsFalse();

        var entries = logs.Entries.Where(e => e.Level == LogLevel.Error).ToList();
        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Message).DoesNotContain("secret-draft").And.DoesNotContain("token");
    }

    [Test]
    public async Task OptionsThatFailValidation_AnswerNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // A policy that does not exist makes the options accessor throw; the answer is still no.
        await using var provider = Build(null, s =>
            _ = s.AddSingleton<Microsoft.Extensions.Options.IOptions<ForgeCmsAdminOptions>>(new ThrowingOptions())
        );
        _ = await Assert.That(await Ask(provider, Context(provider, AdminHost.RequiredRole), ct)).IsFalse();
    }

    [Test]
    public async Task CancelledByCaller_Propagates(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole, s =>
            _ = s.AddSingleton<IAuthorizationService>(new ThrowingAuthorizationService())
        );
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ThrowingAuthorizationService.Exception = new OperationCanceledException(cts.Token);
        await cts.CancelAsync();
        try
        {
            _ = await Assert
                .That(async () => await Ask(provider, Context(provider, AdminHost.RequiredRole), cts.Token))
                .Throws<OperationCanceledException>();
        }
        finally
        {
            ThrowingAuthorizationService.Exception = new InvalidOperationException("boom");
        }
    }

    [Test]
    public async Task OperationCanceledWithoutCallerCancellation_AnswersNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole, s =>
            _ = s.AddSingleton<IAuthorizationService>(new ThrowingAuthorizationService())
        );
        ThrowingAuthorizationService.Exception = new OperationCanceledException();
        try
        {
            _ = await Assert.That(await Ask(provider, Context(provider, AdminHost.RequiredRole), ct)).IsFalse();
        }
        finally
        {
            ThrowingAuthorizationService.Exception = new InvalidOperationException("boom");
        }
    }

    [Test]
    public async Task Decision_IsNotCachedBetweenRequests(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        var yes = Context(provider, AdminHost.RequiredRole);
        var no = Context(provider, "reader");
        _ = await Assert.That(await Ask(provider, yes, ct)).IsTrue();
        _ = await Assert.That(await Ask(provider, no, ct)).IsFalse();
        _ = await Assert.That(await Ask(provider, yes, ct)).IsTrue();
    }

    [Test]
    public async Task Decision_UsesTheAdminPolicyInstance(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var recorder = new RecordingAuthorizationService();
        await using var provider = Build(AdminHost.RequireAdminRole, s =>
            _ = s.AddSingleton<IAuthorizationService>(recorder)
        );
        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ForgeCmsAdminOptions>>().Value;

        _ = await Ask(provider, Context(provider, AdminHost.RequiredRole), ct);

        _ = await Assert.That(ReferenceEquals(recorder.Requirements, options.Policy!.Requirements)).IsTrue();
    }

    [Test]
    public async Task Authorizer_NeverTouchesTheResponse(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        foreach (var role in new[] { null, "reader", AdminHost.RequiredRole })
        {
            var context = Context(provider, role);
            _ = await Ask(provider, context, ct);
            _ = await Assert.That(context.Response.HasStarted).IsFalse();
            _ = await Assert.That(context.Response.StatusCode).IsEqualTo(200);
            _ = await Assert.That(context.Response.Headers.Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task AddForgeCmsAdmin_RegistersTheAuthorizer(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Build(AdminHost.RequireAdminRole);
        _ = await Assert.That(provider.GetService<IPreviewAuthorizer>()).IsNotNull();
    }

    private sealed class ThrowingOptions : Microsoft.Extensions.Options.IOptions<ForgeCmsAdminOptions>
    {
        public ForgeCmsAdminOptions Value => throw new InvalidOperationException("no policy");
    }

    private sealed class ThrowingAuthorizationService : IAuthorizationService
    {
        public static Exception Exception { get; set; } = new InvalidOperationException("boom");

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements
        ) => throw Exception;

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            throw Exception;
    }

    private sealed class RecordingAuthorizationService : IAuthorizationService
    {
        public IEnumerable<IAuthorizationRequirement>? Requirements { get; private set; }

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements
        )
        {
            Requirements = requirements;
            return Task.FromResult(AuthorizationResult.Failed());
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(AuthorizationResult.Failed());
    }

    private sealed class ListLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new ListLogger(Entries);

        public void Dispose() { }

        private sealed class ListLogger(List<(LogLevel, string)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            ) => entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
