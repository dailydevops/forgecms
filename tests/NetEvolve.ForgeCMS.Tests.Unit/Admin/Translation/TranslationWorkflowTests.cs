namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Translation;
using NetEvolve.ForgeCMS.Admin.Translation;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class TranslationWorkflowTests
{
    [Test]
    public async Task Prepare_SendsNothing_AndDescribesWhatWillBeSent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();

        var (preview, error) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        _ = await Assert.That(error).IsNull();
        _ = await Assert.That(host.Provider.Calls).IsEmpty();
        _ = await Assert.That(preview!.Provider.Name).IsEqualTo("Fake Translator");
        _ = await Assert.That(preview.SourceLanguage).IsEqualTo("en");
        _ = await Assert.That(preview.TargetPath.Value).IsEqualTo("blog/hello.de.md");
        // Title, description and one body paragraph.
        _ = await Assert.That(preview.SegmentCount).IsEqualTo(3);
        _ = await Assert
            .That(preview.CharacterCount)
            .IsEqualTo("HELLO".Length + "A short description".Length + "Body".Length);
        _ = await Assert.That(preview.WordCount).IsEqualTo(1 + 3 + 1);
    }

    [Test]
    public async Task Confirm_SendsToTheProvider_AndSavesADraftThroughTheSaveCommand(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();
        var (preview, _) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

        _ = await Assert.That(outcome.Error).IsNull();
        _ = await Assert.That(host.Provider.Calls).HasSingleItem();
        _ = await Assert.That(host.Provider.Calls[0].From).IsEqualTo("en");
        _ = await Assert.That(host.Provider.Calls[0].To).IsEqualTo("de");
        var stored = await host.Roles.Store.GetAsync(new ContentPath("blog/hello.de.md"), cancellationToken);
        _ = await Assert.That(stored).IsNotNull();
        _ = await Assert.That(stored!.Draft).IsTrue();
        _ = await Assert.That(stored.Title).IsEqualTo("[de] HELLO");
        _ = await Assert.That(stored.Body).IsEqualTo("[de] Body");
        _ = await Assert.That(stored.Metadata["description"]).IsEqualTo("[de] A short description");
        _ = await Assert.That(stored.Metadata.ContainsKey("tags")).IsTrue();
        _ = await Assert.That(stored.Metadata.ContainsKey("permalink")).IsFalse();
        // The save handler set the owner from the actor: the normal save command ran.
        _ = await Assert.That(stored.OwnerId).IsEqualTo("author-1");
        // The source stays as it was.
        var original = await host.Roles.Store.GetAsync(source.Path, cancellationToken);
        _ = await Assert.That(original!.Title).IsEqualTo("HELLO");
        _ = await Assert.That(original.Draft).IsFalse();
    }

    [Test]
    public async Task Targets_MarkExistingVariantsAsUnavailable_AndExcludeTheSourceLanguage(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();
        _ = await host.SeedAsync("blog/hello.de.md");

        var targets = await host.Workflow.TargetsAsync(source, cancellationToken);

        _ = await Assert.That(targets.Select(t => t.Language.Tag)).IsEquivalentTo(["de", "fr"]);
        _ = await Assert.That(targets.Single(t => t.Language.Tag == "de").Available).IsFalse();
        _ = await Assert.That(targets.Single(t => t.Language.Tag == "fr").Available).IsTrue();
    }

    [Test]
    public async Task Prepare_ForAnExistingVariant_IsRejected(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();
        _ = await host.SeedAsync("blog/hello.de.md");

        var (preview, error) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        _ = await Assert.That(preview).IsNull();
        _ = await Assert.That(error).IsEqualTo("VariantExists");
    }

    [Test]
    public async Task Confirm_WhenTheVariantAppearedAfterThePreview_SendsNothing_AndKeepsTheExistingVariant(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();
        var (preview, _) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);
        var existing = await host.SeedAsync("blog/hello.de.md");

        var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

        _ = await Assert.That(outcome.Error).IsEqualTo("VariantExists");
        _ = await Assert.That(host.Provider.Calls).IsEmpty();
        _ = await Assert
            .That((await host.Roles.Store.GetAsync(existing.Path, cancellationToken))!.Version)
            .IsEqualTo(existing.Version);
    }

    [Test]
    [Arguments("blog/hello.md", "fr", "blog/hello.fr.md")]
    [Arguments("blog/hello.de.md", "fr", "blog/hello.fr.md")]
    [Arguments("blog/hello.de.md", "en", "blog/hello.md")]
    [Arguments("de/blog/hello.md", "fr", "fr/blog/hello.md")]
    [Arguments("de/blog/hello.md", "en", "blog/hello.md")]
    [Arguments("de/blog/hello.de.md", "fr", "fr/blog/hello.md")]
    [Arguments("de/blog/hello.de.md", "en", "blog/hello.md")]
    [Arguments("de/blog/hello.en.md", "fr", "fr/blog/hello.md")]
    [Arguments("blog/v1.2.md", "de", "blog/v1.2.de.md")]
    public async Task VariantPath_FollowsTheLayoutOfTheSource(
        string source,
        string target,
        string expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var site = new LanguageSite().Current;

        var path = TranslationWorkflow.VariantPath(site, source, site.FindLanguage(target)!);

        _ = await Assert.That(path!.Value.Value).IsEqualTo(expected);
    }

    [Test]
    public async Task Confirm_ForASourceWithLanguageFolderAndSuffix_SavesTheVariantInTheFolderLayout(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = Directory.CreateTempSubdirectory("forgecms-translate-");
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "de", "blog"));
            await File.WriteAllTextAsync(
                Path.Combine(folder.FullName, "hello.de.md"),
                "---\ntitle: Hallo\n---\nText\n",
                cancellationToken
            );
            using var host = new TranslationHost();
            using var store = new FlatFileContentStore(
                new PathGuard(root.FullName),
                new LanguageSite(),
                Options.Create(new FlatFileOptions()),
                NullLogger<FlatFileContentStore>.Instance
            );
            _ = host.Roles.Context.Services.AddSingleton<IContentStore>(store);
            var source = await store.GetAsync(new ContentPath("de/blog/hello.de.md"), cancellationToken);
            var (preview, _) = await host.Workflow.PrepareAsync(source!, "fr", "Fake Translator", cancellationToken);

            var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

            _ = await Assert.That(outcome.Error).IsNull();
            _ = await Assert.That(outcome.Saved!.Path.Value).IsEqualTo("fr/blog/hello.md");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task VariantPath_ForANonMarkdownFile_IsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var site = new LanguageSite().Current;

        _ = await Assert
            .That(TranslationWorkflow.VariantPath(site, "blog/data.txt", site.FindLanguage("de")!))
            .IsNull();
    }

    [Test]
    public async Task ViewerWithoutTheRight_CannotPrepareOrConfirm_AndNothingIsSent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost(RoleHost.ViewerClaim);
        var source = await host.SeedAsync();

        var (preview, error) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        _ = await Assert.That(preview).IsNull();
        _ = await Assert.That(error).IsEqualTo("Denied");
        _ = await Assert.That(host.Provider.Calls).IsEmpty();
    }

    [Test]
    public async Task RightLostAfterThePreview_Confirm_SendsNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();
        var (preview, _) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        host.Roles.State.Replace("author-1", RoleHost.ViewerClaim, raise: false);
        var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

        _ = await Assert.That(outcome.Error).IsEqualTo("Denied");
        _ = await Assert.That(host.Provider.Calls).IsEmpty();
        _ = await Assert.That(await host.Roles.Store.GetAsync(preview!.TargetPath, cancellationToken)).IsNull();
    }

    [Test]
    public async Task Prepare_WithAnUnknownProviderOrLanguage_IsRejected(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        var source = await host.SeedAsync();

        var (_, unknownProvider) = await host.Workflow.PrepareAsync(source, "de", "Nobody", cancellationToken);
        var (_, unknownLanguage) = await host.Workflow.PrepareAsync(source, "xx", "Fake Translator", cancellationToken);

        _ = await Assert.That(unknownProvider).IsEqualTo("ChoiceInvalid");
        _ = await Assert.That(unknownLanguage).IsEqualTo("ChoiceInvalid");
    }

    [Test]
    public async Task Confirm_WhenTheProviderFails_SavesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        host.Provider.Behavior = _ => TranslationResult.Failure("quota exceeded");
        var source = await host.SeedAsync();
        var (preview, _) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

        _ = await Assert.That(outcome.Error).IsEqualTo("ProviderFailed");
        _ = await Assert.That(outcome.Reason).IsEqualTo("quota exceeded");
        _ = await Assert.That(await host.Roles.Store.GetAsync(preview!.TargetPath, cancellationToken)).IsNull();
    }

    [Test]
    public async Task Confirm_WhenTheProviderThrows_SavesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        host.Provider.Behavior = _ => throw new InvalidOperationException("boom");
        var source = await host.SeedAsync();
        var (preview, _) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

        _ = await Assert.That(outcome.Error).IsEqualTo("ProviderError");
        _ = await Assert.That(outcome.Reason).IsNull();
        _ = await Assert.That(await host.Roles.Store.GetAsync(preview!.TargetPath, cancellationToken)).IsNull();
    }

    [Test]
    public async Task Confirm_WhenTheProviderReturnsTheWrongCount_SavesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();
        host.Provider.Behavior = _ => TranslationResult.Success(["only one"]);
        var source = await host.SeedAsync();
        var (preview, _) = await host.Workflow.PrepareAsync(source, "de", "Fake Translator", cancellationToken);

        var outcome = await host.Workflow.ConfirmAsync(preview!, cancellationToken);

        _ = await Assert.That(outcome.Error).IsEqualTo("ProviderMismatch");
        _ = await Assert.That(await host.Roles.Store.GetAsync(preview!.TargetPath, cancellationToken)).IsNull();
    }

    [Test]
    public async Task Find_WithAnInvalidOrMissingPath_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new TranslationHost();

        _ = await Assert.That(await host.Workflow.FindAsync("../x.md", cancellationToken)).IsNull();
        _ = await Assert.That(await host.Workflow.FindAsync("blog/none.md", cancellationToken)).IsNull();
    }
}
