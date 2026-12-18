namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Authorization;

using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;

public class SessionRevalidationOptionsTests
{
    private static ForgeCmsAdminOptions Valid()
    {
        var options = new ForgeCmsAdminOptions();
        options.RequirePolicy(p => p.RequireClaim("role", "x"));
        options.MapRoles("role", "x", AdminRole.Admin);
        return options;
    }

    [Test]
    public async Task Default_IsFiveMinutes()
    {
        _ = await Assert
            .That(new ForgeCmsAdminOptions().SessionRevalidationInterval)
            .IsEqualTo(TimeSpan.FromMinutes(5));
        _ = await Assert.That(ForgeCmsAdminOptions.MinSessionRevalidationInterval).IsEqualTo(TimeSpan.FromMinutes(1));
        _ = await Assert.That(ForgeCmsAdminOptions.MaxSessionRevalidationInterval).IsEqualTo(TimeSpan.FromHours(1));
    }

    [Test]
    [Arguments(60, true)]
    [Arguments(3600, true)]
    [Arguments(300, true)]
    [Arguments(59, false)]
    [Arguments(3601, false)]
    [Arguments(0, false)]
    [Arguments(-300, false)]
    public async Task Interval_IsBoundedFromOneMinuteToOneHour(int seconds, bool valid)
    {
        var options = Valid();
        options.SessionRevalidationInterval = TimeSpan.FromSeconds(seconds);

        var result = new ForgeCmsAdminOptionsValidator().Validate(null, options);

        _ = await Assert.That(result.Succeeded).IsEqualTo(valid);
    }

    [Test]
    public async Task Registration_AddsTheHandlerAndAClock_WithoutAValidator()
    {
        var services = new ServiceCollection().AddLogging().AddForgeCmsAdmin(o => { });

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        _ = await Assert
            .That(scope.ServiceProvider.GetServices<CircuitHandler>().OfType<AdminSessionRevalidator>().Count())
            .IsEqualTo(1);
        _ = await Assert.That(provider.GetRequiredService<TimeProvider>()).IsEqualTo(TimeProvider.System);
        _ = await Assert.That(services.Any(d => d.ServiceType == typeof(IAdminSignInValidator))).IsFalse();
        _ = await Assert
            .That(
                services.Any(d =>
                    d.ServiceType == typeof(Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider)
                    && d.ImplementationType?.Namespace?.StartsWith("NetEvolve", StringComparison.Ordinal) == true
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task Registration_KeepsAClockTheHostRegisteredFirst()
    {
        var clock = new FakeTimeProvider();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(clock)
            .AddForgeCmsAdmin(o => { });

        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<TimeProvider>()).IsEqualTo(clock);
    }
}
