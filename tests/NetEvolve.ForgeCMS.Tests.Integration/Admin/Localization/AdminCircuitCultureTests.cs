namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Localization;

using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>
/// Proof that an interactive circuit keeps the culture the admin's request localization chose: the first render and a later
/// interaction (navigation inside the circuit) are both localized. Runs against the real Blazor hub, without a browser.
/// </summary>
public class AdminCircuitCultureTests
{
    [Test]
    public async Task Circuit_German_KeepsTheLanguageAfterTheFirstInteraction(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);
        await using var circuit = new CircuitClient(app, "/admin", "de");
        await circuit.StartAsync(ct);

        _ = await Assert
            .That(await circuit.WaitForTextAsync("Willkommen in der ForgeCMS-Administration.", ct))
            .IsTrue();

        await circuit.NavigateAsync("does-not-exist", ct);

        _ = await Assert.That(await circuit.WaitForTextAsync("Seite nicht gefunden", ct)).IsTrue();
        _ = await Assert.That(circuit.Batches.ToString()).DoesNotContain("Page not found");
    }

    [Test]
    public async Task Circuit_Default_StaysEnglishAfterTheFirstInteraction(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/admin", ct);
        await using var circuit = new CircuitClient(app, "/admin", "fr");
        await circuit.StartAsync(ct);

        _ = await Assert.That(await circuit.WaitForTextAsync("Welcome to the ForgeCMS admin.", ct)).IsTrue();

        await circuit.NavigateAsync("does-not-exist", ct);

        _ = await Assert.That(await circuit.WaitForTextAsync("Page not found", ct)).IsTrue();
        _ = await Assert.That(circuit.Batches.ToString()).DoesNotContain("Seite nicht gefunden");
    }
}
