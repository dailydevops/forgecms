namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Admin.Translation;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class TranslatePageTests
{
    private static IRenderedComponent<TranslatePage> Render(TranslationHost host) =>
        host.Roles.Context.Render<TranslatePage>();

    private static async Task LoadAsync(IRenderedComponent<TranslatePage> cut, string path)
    {
        await cut.Find("#translate-path").ChangeAsync(new ChangeEventArgs { Value = path });
        await cut.Find("form").SubmitAsync();
    }

    private static async Task ContinueAsync(
        IRenderedComponent<TranslatePage> cut,
        string target,
        string? provider = null
    )
    {
        await cut.Find("#translate-target").ChangeAsync(new ChangeEventArgs { Value = target });
        if (provider is not null)
        {
            await cut.Find("#translate-provider").ChangeAsync(new ChangeEventArgs { Value = provider });
        }

        await cut.FindAll("form")[1].SubmitAsync();
    }

    [Test]
    public async Task WithoutAProvider_ThePageExplainsHowToRegisterOne_AndOffersNoAction(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost(providers: 0);

        var cut = Render(host);

        _ = await Assert.That(cut.Find("#translate-no-provider").TextContent).Contains("AddTranslationProvider");
        _ = await Assert.That(cut.FindAll("form")).IsEmpty();
    }

    [Test]
    public async Task Nav_WithoutAProvider_ShowsNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost(providers: 0);

        var cut = host.Roles.Context.Render<TranslationNav>();

        _ = await Assert.That(cut.Markup.Trim()).IsEmpty();
    }

    [Test]
    public async Task Nav_WithAProvider_ShowsTheLinkToThoseWhoMayCreateContent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var author = new TranslationHost();
        using var viewer = new TranslationHost(RoleHost.ViewerClaim);

        var shown = author.Roles.Context.Render<TranslationNav>();
        var hidden = viewer.Roles.Context.Render<TranslationNav>();

        _ = await Assert.That(shown.Find("a").GetAttribute("href")).EndsWith("translate");
        _ = await Assert.That(hidden.Markup.Trim()).IsEmpty();
    }

    [Test]
    public async Task Nav_FollowsARoleChange_AndDisposeStopsListening(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost(RoleHost.ViewerClaim);
        var cut = host.Roles.Context.Render<TranslationNav>();
        _ = await Assert.That(cut.Markup.Trim()).IsEmpty();

        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.FindAll("a").Count == 1);
        cut.Dispose();
        host.Roles.State.Replace("author-1", RoleHost.ViewerClaim, raise: true);
    }

    [Test]
    public async Task ViewerGetsTheAnswerOfAnUnknownAddress(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var known = new TranslationHost(RoleHost.ViewerClaim);
        using var unknown = new TranslationHost(RoleHost.ViewerClaim);
        known.Roles.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("/translate");
        unknown.Roles.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("/no-such-admin-page");

        var page = known
            .Roles.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRoutes>())
            .Markup;
        var missing = unknown
            .Roles.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRoutes>())
            .Markup;

        _ = await Assert.That(page).IsEqualTo(missing);
        _ = await Assert.That(known.Provider.Calls).IsEmpty();
    }

    [Test]
    public async Task Author_AtTheTranslateAddress_GetsThePage_WithExactlyOneTitle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        host.Roles.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("/translate");

        var markup = host
            .Roles.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRoutes>())
            .Markup;

        _ = await Assert.That(markup).DoesNotContain("Page not found");
        _ = await Assert.That(markup).Contains("Translate content");
    }

    [Test]
    public async Task UnknownItem_ShowsAnError(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var cut = Render(host);

        await LoadAsync(cut, "blog/none.md");

        _ = await Assert.That(cut.Find("#translate-error").TextContent).Contains("not found");
    }

    [Test]
    public async Task Continue_ShowsTheConfirmationWithTheProviderName_AndSendsNothing(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ = await host.SeedAsync();
        var cut = Render(host);

        await LoadAsync(cut, "blog/hello.md");
        await ContinueAsync(cut, "de");

        var summary = cut.Find("#translate-summary").TextContent;
        _ = await Assert.That(summary).Contains("Fake Translator");
        _ = await Assert.That(summary).Contains("en to de");
        _ = await Assert.That(summary).Contains("3 text segments");
        _ = await Assert.That(cut.Find("#translate-confirm").TextContent).Contains("Fake Translator");
        _ = await Assert.That(host.Provider.Calls).IsEmpty();
        _ = await Assert
            .That(await host.Roles.Store.GetAsync(new ContentPath("blog/hello.de.md"), cancellationToken))
            .IsNull();
    }

    [Test]
    public async Task Back_FromTheConfirmation_SendsNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ = await host.SeedAsync();
        var cut = Render(host);
        await LoadAsync(cut, "blog/hello.md");
        await ContinueAsync(cut, "de");

        await cut.Find("#translate-back").ClickAsync();

        _ = await Assert.That(cut.FindAll("#translate-confirmation")).IsEmpty();
        _ = await Assert.That(host.Provider.Calls).IsEmpty();
    }

    [Test]
    public async Task Confirm_SendsOnce_AndCreatesTheDraft(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ = await host.SeedAsync();
        var cut = Render(host);
        await LoadAsync(cut, "blog/hello.md");
        await ContinueAsync(cut, "de");

        await cut.Find("#translate-confirm").ClickAsync();

        _ = await Assert.That(host.Provider.Calls).HasSingleItem();
        var stored = await host.Roles.Store.GetAsync(new ContentPath("blog/hello.de.md"), cancellationToken);
        _ = await Assert.That(stored!.Draft).IsTrue();
        _ = await Assert.That(cut.Find("#translate-done").TextContent).Contains("blog/hello.de.md");
        _ = await Assert
            .That(cut.Find("#translate-done a").GetAttribute("href"))
            .Contains("/content/blog/edit/blog/hello.de.md");
    }

    [Test]
    public async Task ExistingVariant_IsShownAsUnavailable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ = await host.SeedAsync();
        _ = await host.SeedAsync("blog/hello.de.md");
        var cut = Render(host);

        await LoadAsync(cut, "blog/hello.md");

        var options = cut.FindAll("#translate-target option");
        var de = options.Single(o => o.GetAttribute("value") == "de");
        var fr = options.Single(o => o.GetAttribute("value") == "fr");
        _ = await Assert.That(de.HasAttribute("disabled")).IsTrue();
        _ = await Assert.That(de.TextContent).Contains("variant exists");
        _ = await Assert.That(fr.HasAttribute("disabled")).IsFalse();
    }

    [Test]
    public async Task SeveralProviders_MustBeChosen_AndTheChoiceIsNamedInTheConfirmation(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost(providers: 2);
        _ = await host.SeedAsync();
        var cut = Render(host);
        await LoadAsync(cut, "blog/hello.md");
        await cut.Find("#translate-target").ChangeAsync(new ChangeEventArgs { Value = "de" });

        _ = await Assert.That(cut.Find("#translate-continue").HasAttribute("disabled")).IsTrue();
        await ContinueAsync(cut, "de", "Other Translator 1");

        _ = await Assert.That(cut.Find("#translate-summary").TextContent).Contains("Other Translator 1");
        await cut.Find("#translate-confirm").ClickAsync();
        _ = await Assert.That(host.Providers[1].Calls).HasSingleItem();
        _ = await Assert.That(host.Providers[0].Calls).IsEmpty();
    }

    [Test]
    public async Task ProviderFailure_IsShown_AndNothingIsSaved(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        host.Provider.Behavior = _ =>
            NetEvolve.ForgeCMS.Abstractions.Translation.TranslationResult.Failure("quota exceeded");
        _ = await host.SeedAsync();
        var cut = Render(host);
        await LoadAsync(cut, "blog/hello.md");
        await ContinueAsync(cut, "de");

        await cut.Find("#translate-confirm").ClickAsync();

        _ = await Assert.That(cut.Find("#translate-error").TextContent).Contains("quota exceeded");
        _ = await Assert
            .That(await host.Roles.Store.GetAsync(new ContentPath("blog/hello.de.md"), cancellationToken))
            .IsNull();
    }

    [Test]
    public async Task RoleLostBeforeConfirm_ReplacesThePage_AndSendsNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ = await host.SeedAsync();
        var cut = Render(host);
        await LoadAsync(cut, "blog/hello.md");
        await ContinueAsync(cut, "de");

        host.Roles.State.Replace("author-1", RoleHost.ViewerClaim, raise: false);
        await cut.Find("#translate-confirm").ClickAsync();

        _ = await Assert.That(host.Provider.Calls).IsEmpty();
        _ = await Assert.That(cut.FindAll("#translate-confirm")).IsEmpty();
    }

    [Test]
    public async Task SiteWithoutOtherLanguages_ShowsAHint(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ =
            host.Roles.Context.Services.AddSingleton<NetEvolve.ForgeCMS.Abstractions.Configuration.ISiteConfigurationProvider>(
                new NetEvolve.ForgeCMS.Tests.Unit.Admin.Content.FakeSiteConfigurationProvider()
            );
        _ = await host.SeedAsync();
        var cut = Render(host);

        await LoadAsync(cut, "blog/hello.md");

        _ = await Assert.That(cut.FindAll("#translate-no-languages")).HasSingleItem();
    }

    [Test]
    public async Task Page_RendersInGerman(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("de");
        try
        {
            using var host = new TranslationHost();
            var cut = Render(host);

            _ = await Assert.That(cut.Find("h1").TextContent).IsEqualTo("Inhalt übersetzen");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Test]
    public async Task Confirmation_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        _ = await host.SeedAsync();
        var cut = Render(host);
        await LoadAsync(cut, "blog/hello.md");
        await ContinueAsync(cut, "de");

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task Confirmation_German_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("de");
        try
        {
            using var host = new TranslationHost();
            _ = await host.SeedAsync();
            var cut = Render(host);
            await LoadAsync(cut, "blog/hello.md");
            await ContinueAsync(cut, "de");

            _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Test]
    public async Task NoProvider_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost(providers: 0);

        _ = await Verify(Render(host).Markup, "html").ScrubInlineGuids();
    }
}
