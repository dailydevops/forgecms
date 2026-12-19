namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.Pulse.Extensibility;

/// <summary>The review step: transitions per role, the reserved keys of a save, versions, events and the audit trail.</summary>
public sealed class ReviewCommandTests : IDisposable
{
    private const string Me = "user-me";
    private const string Other = "user-other";
    private static readonly DateTimeOffset Now = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);

    private readonly InMemoryContentStore _content = new();
    private readonly RecordingEventHandler<ContentChanged> _events = new();
    private readonly FakeTimeProvider _time = new(Now);
    private ServiceProvider? _provider;

    public void Dispose() => _provider?.Dispose();

    private sealed class Config(bool review) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new(
                "Synthetic site",
                new Uri("https://example.test/"),
                [],
                null,
                "en",
                [],
                MissingTranslationMode.Fallback,
                review
            );
    }

    public enum Role
    {
        Author,
        Editor,
        Admin,
    }

    private void Build(Role role, bool review = true, bool withConfiguration = true, ICmsAuthorizer? authorizer = null)
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging()
            .AddSingleton<IContentStore>(_content)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IEventHandler<ContentChanged>>(_events)
            .AddSingleton<TimeProvider>(_time)
            .AddSingleton<ICmsAuthorizer>(
                authorizer
                    ?? role switch
                    {
                        Role.Author => FixedRightsAuthorizer.ForAuthor(),
                        Role.Editor => FixedRightsAuthorizer.ForEditor(),
                        _ => FixedRightsAuthorizer.AllowAll,
                    }
            )
            .AddSingleton<ICurrentActorService>(new FixedActorService(new CmsActor(Me)))
            .AddForgeCms()
            .UseTempAuditDirectory();
        if (withConfiguration)
        {
            _ = services.AddSingleton<ISiteConfigurationProvider>(new Config(review));
        }

        _provider = services.BuildServiceProvider();
    }

    private async Task<TResult> SendAsync<TCommand, TResult>(TCommand command)
        where TCommand : ICommand<TResult>
    {
        using var scope = _provider!.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .SendAsync<TCommand, TResult>(command, default);
    }

    private Task<ContentItem> SaveAsync(ContentItem item, ContentVersion? expected = null) =>
        SendAsync<SaveContent, ContentItem>(new SaveContent(item, expected));

    private Task<ContentItem> SubmitAsync(ContentItem item) =>
        SendAsync<SubmitContentForReview, ContentItem>(new SubmitContentForReview(item.Path, item.Version!.Value));

    private Task<ContentItem> WithdrawAsync(ContentItem item) =>
        SendAsync<WithdrawContentFromReview, ContentItem>(
            new WithdrawContentFromReview(item.Path, item.Version!.Value)
        );

    private Task<ContentItem> ApproveAsync(ContentItem item, DateTimeOffset? publishAt = null) =>
        SendAsync<ApproveContent, ContentItem>(new ApproveContent(item.Path, item.Version!.Value, publishAt));

    private Task<ContentItem> RejectAsync(ContentItem item) =>
        SendAsync<RejectContent, ContentItem>(new RejectContent(item.Path, item.Version!.Value));

    private static ContentItem Item(
        string path = "docs/a.md",
        bool draft = true,
        string? owner = Me,
        params (string Key, object? Value)[] metadata
    ) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "A",
            Draft = draft,
            OwnerId = owner,
            Metadata = metadata.ToDictionary(m => m.Key, m => m.Value),
        };

    private Task<ContentItem> Seed(
        bool draft = true,
        bool inReview = false,
        string? owner = Me,
        params (string Key, object? Value)[] metadata
    ) =>
        _content
            .SaveAsync(
                Item("docs/a.md", draft, owner, inReview ? [.. metadata, ("status", "review")] : metadata),
                null,
                default
            )
            .AsTask();

    private static object? Meta(ContentItem item, string key) => item.Metadata.GetValueOrDefault(key);

    // --- submit ---

    [Test]
    [Arguments(Role.Author)]
    [Arguments(Role.Editor)]
    [Arguments(Role.Admin)]
    public async Task Submit_OwnDraft_SetsStatusReviewAndStaysADraft(Role role)
    {
        Build(role);
        var seeded = await Seed(metadata: ("tags", "x"));

        var saved = await SubmitAsync(seeded);

        _ = await Assert.That(saved.Draft).IsTrue();
        _ = await Assert.That(Meta(saved, "status")).IsEqualTo("review");
        _ = await Assert.That(Meta(saved, "tags")).IsEqualTo("x");
        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
        _ = await Assert.That(saved.Version).IsNotEqualTo(seeded.Version);
        var changed = await Assert.That(_events.Events).HasSingleItem();
        _ = await Assert.That(changed!.SubjectId).IsEqualTo(Me);
        _ = await Assert.That(changed.Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(changed.Version).IsEqualTo(saved.Version);
    }

    [Test]
    public async Task Submit_StepOff_IsAnInvalidTransition()
    {
        Build(Role.Author, review: false);
        var seeded = await Seed();

        _ = await Assert.That(async () => await SubmitAsync(seeded)).Throws<InvalidReviewTransitionException>();
        _ = await Assert.That(_events.Events).IsEmpty();
    }

    [Test]
    public async Task Submit_WithoutAConfigurationProvider_BehavesLikeTheStepOff()
    {
        Build(Role.Author, withConfiguration: false);
        var seeded = await Seed();

        _ = await Assert.That(async () => await SubmitAsync(seeded)).Throws<InvalidReviewTransitionException>();
    }

    [Test]
    public async Task Submit_AlreadyInReview_IsAnInvalidTransition()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true);

        _ = await Assert.That(async () => await SubmitAsync(seeded)).Throws<InvalidReviewTransitionException>();
    }

    [Test]
    public async Task Submit_PublishedItem_IsAnInvalidTransition()
    {
        Build(Role.Editor);
        var seeded = await Seed(draft: false);

        _ = await Assert.That(async () => await SubmitAsync(seeded)).Throws<InvalidReviewTransitionException>();
    }

    [Test]
    public async Task Submit_ForeignOrMissingItem_IsDenied_WithoutTellingWhich()
    {
        Build(Role.Editor);
        var foreign = await Seed(owner: Other);

        _ = await Assert.That(async () => await SubmitAsync(foreign)).Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () =>
                await SendAsync<SubmitContentForReview, ContentItem>(
                    new SubmitContentForReview(new ContentPath("docs/none.md"), new ContentVersion("v"))
                )
            )
            .Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Submit_WithoutEditOwn_IsDenied()
    {
        Build(Role.Author, authorizer: new FixedRightsAuthorizer([CmsRight.CreateDraft]));
        var seeded = await Seed();

        _ = await Assert.That(async () => await SubmitAsync(seeded)).Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Submit_WithAStaleVersion_IsAConflict()
    {
        Build(Role.Author);
        var seeded = await Seed();

        _ = await Assert
            .That(async () =>
                await SendAsync<SubmitContentForReview, ContentItem>(
                    new SubmitContentForReview(seeded.Path, new ContentVersion("stale"))
                )
            )
            .Throws<ContentConflictException>();
    }

    // --- withdraw ---

    [Test]
    public async Task Withdraw_OwnItemInReview_RemovesTheStatusAndStaysADraft()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true, metadata: ("tags", "x"));

        var saved = await WithdrawAsync(seeded);

        _ = await Assert.That(saved.Draft).IsTrue();
        _ = await Assert.That(saved.Metadata.ContainsKey("status")).IsFalse();
        _ = await Assert.That(Meta(saved, "tags")).IsEqualTo("x");
        _ = await Assert.That((await Assert.That(_events.Events).HasSingleItem())!.SubjectId).IsEqualTo(Me);
    }

    [Test]
    public async Task Withdraw_NotInReview_IsAnInvalidTransition()
    {
        Build(Role.Author);
        var seeded = await Seed();

        _ = await Assert.That(async () => await WithdrawAsync(seeded)).Throws<InvalidReviewTransitionException>();
    }

    [Test]
    public async Task Withdraw_StepOff_IsAnInvalidTransition()
    {
        Build(Role.Author, review: false);
        var seeded = await Seed(inReview: true);

        _ = await Assert.That(async () => await WithdrawAsync(seeded)).Throws<InvalidReviewTransitionException>();
    }

    [Test]
    public async Task Withdraw_ForeignItem_IsDenied()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true, owner: Other);

        _ = await Assert.That(async () => await WithdrawAsync(seeded)).Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Withdraw_WithAStaleVersion_IsAConflict()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true);

        _ = await Assert
            .That(async () =>
                await SendAsync<WithdrawContentFromReview, ContentItem>(
                    new WithdrawContentFromReview(seeded.Path, new ContentVersion("stale"))
                )
            )
            .Throws<ContentConflictException>();
    }

    // --- approve ---

    [Test]
    [Arguments(Role.Editor)]
    [Arguments(Role.Admin)]
    public async Task Approve_ItemInReview_PublishesAtOnce(Role role)
    {
        Build(role);
        var seeded = await Seed(inReview: true, owner: Other, metadata: [("publishAt", "2040-01-01"), ("tags", "x")]);

        var saved = await ApproveAsync(seeded);

        _ = await Assert.That(saved.Draft).IsFalse();
        _ = await Assert.That(saved.Metadata.ContainsKey("status")).IsFalse();
        _ = await Assert.That(saved.Metadata.ContainsKey("publishAt")).IsFalse();
        _ = await Assert.That(Meta(saved, "tags")).IsEqualTo("x");
        _ = await Assert.That(saved.OwnerId).IsEqualTo(Other);
        var changed = await Assert.That(_events.Events).HasSingleItem();
        _ = await Assert.That(changed!.SubjectId).IsEqualTo(Me);
    }

    [Test]
    public async Task Approve_AsAuthor_IsDenied()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true);

        _ = await Assert.That(async () => await ApproveAsync(seeded)).Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Approve_WithAFutureInstant_SchedulesIt()
    {
        Build(Role.Editor);
        var seeded = await Seed(inReview: true);

        var saved = await ApproveAsync(seeded, Now.AddDays(2).ToOffset(TimeSpan.FromHours(2)));

        _ = await Assert.That(saved.Draft).IsFalse();
        _ = await Assert.That(Meta(saved, "publishAt")).IsEqualTo("2031-05-08T07:08:09Z");
        _ = await Assert.That(PublishAtRules.TryParse((string)Meta(saved, "publishAt")!, out var due)).IsTrue();
        _ = await Assert.That(due).IsEqualTo(Now.AddDays(2));
    }

    [Test]
    [Arguments(-3600)]
    [Arguments(0)]
    public async Task Approve_WithAPastOrCurrentInstant_PublishesAtOnce(int seconds)
    {
        Build(Role.Editor);
        var seeded = await Seed(inReview: true);

        var saved = await ApproveAsync(seeded, Now.AddSeconds(seconds));

        _ = await Assert.That(saved.Draft).IsFalse();
        _ = await Assert.That(saved.Metadata.ContainsKey("publishAt")).IsFalse();
    }

    [Test]
    public async Task Approve_WithTheLastInstantOfTheCalendar_IsStoredAsAValidValue()
    {
        Build(Role.Editor);
        var seeded = await Seed(inReview: true);

        var saved = await ApproveAsync(seeded, DateTimeOffset.MaxValue.ToOffset(TimeSpan.FromHours(-5)));

        _ = await Assert.That(saved.Draft).IsFalse();
        _ = await Assert.That(PublishAtRules.TryParse((string)Meta(saved, "publishAt")!, out _)).IsTrue();
    }

    [Test]
    public async Task Approve_StepOff_StillWorksForAnItemInReview()
    {
        Build(Role.Editor, review: false);
        var seeded = await Seed(inReview: true);

        var saved = await ApproveAsync(seeded);

        _ = await Assert.That(saved.Draft).IsFalse();
    }

    [Test]
    public async Task Approve_ItemNotInReview_IsAnInvalidTransition()
    {
        Build(Role.Editor);
        var draft = await Seed();
        _ = await Assert.That(async () => await ApproveAsync(draft)).Throws<InvalidReviewTransitionException>();

        var published = await _content.SaveAsync(Item("docs/b.md", false, Me, ("status", "review")), null, default);
        _ = await Assert.That(async () => await ApproveAsync(published)).Throws<InvalidReviewTransitionException>();
        _ = await Assert.That(_events.Events).IsEmpty();
    }

    [Test]
    public async Task Approve_MissingItem_IsNotFound_AndAStaleVersionIsAConflict()
    {
        Build(Role.Editor);
        var seeded = await Seed(inReview: true);

        _ = await Assert
            .That(async () =>
                await SendAsync<ApproveContent, ContentItem>(
                    new ApproveContent(new ContentPath("docs/none.md"), new ContentVersion("v"))
                )
            )
            .Throws<ContentNotFoundException>();
        _ = await Assert
            .That(async () =>
                await SendAsync<ApproveContent, ContentItem>(
                    new ApproveContent(seeded.Path, new ContentVersion("stale"))
                )
            )
            .Throws<ContentConflictException>();
    }

    // --- reject ---

    [Test]
    [Arguments(Role.Editor)]
    [Arguments(Role.Admin)]
    public async Task Reject_ItemInReview_BecomesAPlainDraft(Role role)
    {
        Build(role);
        var seeded = await Seed(inReview: true, owner: Other);

        var saved = await RejectAsync(seeded);

        _ = await Assert.That(saved.Draft).IsTrue();
        _ = await Assert.That(saved.Metadata.ContainsKey("status")).IsFalse();
        _ = await Assert.That((await Assert.That(_events.Events).HasSingleItem())!.SubjectId).IsEqualTo(Me);
    }

    [Test]
    public async Task Reject_AsAuthor_IsDenied()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true);

        _ = await Assert.That(async () => await RejectAsync(seeded)).Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Reject_StepOff_StillWorksForAnItemInReview()
    {
        Build(Role.Editor, review: false);
        var seeded = await Seed(inReview: true);

        _ = await Assert.That((await RejectAsync(seeded)).Metadata.ContainsKey("status")).IsFalse();
    }

    [Test]
    public async Task Reject_ItemNotInReview_IsAnInvalidTransition()
    {
        Build(Role.Editor);
        var seeded = await Seed();

        _ = await Assert.That(async () => await RejectAsync(seeded)).Throws<InvalidReviewTransitionException>();
    }

    [Test]
    public async Task Reject_MissingItem_IsNotFound_AndAStaleVersionIsAConflict()
    {
        Build(Role.Editor);
        var seeded = await Seed(inReview: true);

        _ = await Assert
            .That(async () =>
                await SendAsync<RejectContent, ContentItem>(
                    new RejectContent(new ContentPath("docs/none.md"), new ContentVersion("v"))
                )
            )
            .Throws<ContentNotFoundException>();
        _ = await Assert
            .That(async () =>
                await SendAsync<RejectContent, ContentItem>(new RejectContent(seeded.Path, new ContentVersion("stale")))
            )
            .Throws<ContentConflictException>();
    }

    // --- the exception ---

    [Test]
    public async Task InvalidTransition_MessageIsFixed_AndCarriesNoRequestData()
    {
        Build(Role.Editor);
        var seeded = await Seed();

        var ex = await Assert.That(async () => await ApproveAsync(seeded)).Throws<InvalidReviewTransitionException>();

        _ = await Assert.That(ex!.Message).IsEqualTo(new InvalidReviewTransitionException().Message);
        _ = await Assert.That(ex.Message).DoesNotContain("docs/a.md");
        _ = await Assert.That(ex.Message).DoesNotContain(seeded.Version!.Value.Value);
        _ = await Assert.That(new InvalidReviewTransitionException("m").Message).IsEqualTo("m");
        var inner = new InvalidOperationException();
        _ = await Assert.That(new InvalidReviewTransitionException("m", inner).InnerException).IsSameReferenceAs(inner);
    }

    // --- a save cannot skip the review ---

    [Test]
    public async Task Save_AuthorCreatesPublished_IsDenied_WithTheStepOn()
    {
        Build(Role.Author);

        _ = await Assert
            .That(async () => await SaveAsync(Item(draft: false, owner: null)))
            .Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Save_AuthorCreatesWithStatusOrPublishAt_IsDenied()
    {
        Build(Role.Author);

        _ = await Assert
            .That(async () => await SaveAsync(Item(owner: null, metadata: ("status", "review"))))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SaveAsync(Item(owner: null, metadata: ("Status", "published"))))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SaveAsync(Item(owner: null, metadata: ("publishAt", "2040-01-01"))))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(await _content.GetAsync(new ContentPath("docs/a.md"), default)).IsNull();
    }

    [Test]
    public async Task Save_AuthorUpdatesToPublishedOrWithStatusOrPublishAt_IsDenied()
    {
        Build(Role.Author);
        var seeded = await Seed();

        _ = await Assert
            .That(async () => await SaveAsync(seeded with { Draft = false }, seeded.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () =>
                await SaveAsync(
                    seeded with
                    {
                        Metadata = new Dictionary<string, object?> { ["status"] = "review" },
                    },
                    seeded.Version
                )
            )
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () =>
                await SaveAsync(
                    seeded with
                    {
                        Metadata = new Dictionary<string, object?> { ["publishAt"] = "2040-01-01" },
                    },
                    seeded.Version
                )
            )
            .Throws<PermissionDeniedException>();
        var stored = await _content.GetAsync(seeded.Path, default);
        _ = await Assert.That(stored!.Version).IsEqualTo(seeded.Version);
    }

    [Test]
    public async Task Save_AuthorUpdatesAnItemInReview_IsDenied_ButCanWithdraw()
    {
        Build(Role.Author);
        var seeded = await Seed(inReview: true);

        _ = await Assert
            .That(async () => await SaveAsync(seeded with { Title = "B" }, seeded.Version))
            .Throws<PermissionDeniedException>();
        var withdrawn = await WithdrawAsync(seeded);
        var saved = await SaveAsync(withdrawn with { Title = "B" }, withdrawn.Version);

        _ = await Assert.That(saved.Title).IsEqualTo("B");
        _ = await Assert.That(saved.Draft).IsTrue();
    }

    [Test]
    public async Task Save_AuthorWithTheStepOff_IsUnchanged()
    {
        Build(Role.Author, review: false);

        var created = await SaveAsync(Item(owner: null, metadata: ("status", "idea")));

        _ = await Assert.That(Meta(created, "status")).IsEqualTo("idea");
        _ = await Assert
            .That(async () => await SaveAsync(created with { Draft = false }, created.Version))
            .Throws<PermissionDeniedException>();
    }

    [Test]
    [Arguments(Role.Editor)]
    [Arguments(Role.Admin)]
    public async Task Save_EditorOrAdmin_PublishesDirectly_AlsoTheirOwnItem(Role role)
    {
        Build(role);

        var created = await SaveAsync(Item(draft: false, owner: null));
        var draft = await SaveAsync(Item("docs/b.md", owner: null));
        var published = await SaveAsync(draft with { Draft = false }, draft.Version);

        _ = await Assert.That(created.Draft).IsFalse();
        _ = await Assert.That(published.Draft).IsFalse();
    }

    [Test]
    public async Task Save_EditorOfAnItemInReview_KeepsTheStatus_EvenWhenTheCallerLeavesItOut()
    {
        Build(Role.Editor);
        var seeded = await Seed(inReview: true, owner: Other);

        var withStatus = await SaveAsync(seeded with { Title = "B" }, seeded.Version);
        var without = await SaveAsync(
            withStatus with
            {
                Title = "C",
                Metadata = new Dictionary<string, object?>(),
            },
            withStatus.Version
        );

        _ = await Assert.That(withStatus.Draft).IsTrue();
        _ = await Assert.That(Meta(withStatus, "status")).IsEqualTo("review");
        _ = await Assert.That(without.Draft).IsTrue();
        _ = await Assert.That(Meta(without, "status")).IsEqualTo("review");
        _ = await Assert.That(without.Title).IsEqualTo("C");
    }

    [Test]
    public async Task Save_EditorOfAPlainDraft_DoesNotGainAStatus()
    {
        Build(Role.Editor);
        var seeded = await Seed(owner: Other);

        var saved = await SaveAsync(seeded with { Title = "B" }, seeded.Version);

        _ = await Assert.That(saved.Metadata.ContainsKey("status")).IsFalse();
    }

    // --- the audit trail ---

    [Test]
    public async Task EveryReviewCommand_IsAuditedWithTheSubject()
    {
        Build(Role.Admin);
        var store = _provider!.GetRequiredService<IAuditStore>();
        var seeded = await Seed();
        var submitted = await SubmitAsync(seeded);
        var withdrawn = await WithdrawAsync(submitted);
        var again = await SubmitAsync(withdrawn);
        var rejected = await RejectAsync(again);
        var third = await SubmitAsync(rejected);
        _ = await ApproveAsync(third);

        var entries = (await store.ReadAsync(new AuditQuery(AuditQuery.MaxPageSize), default)).Entries;

        _ = await Assert.That(entries.Count).IsEqualTo(6);
        foreach (var entry in entries)
        {
            _ = await Assert.That(entry.SubjectId).IsEqualTo(Me);
            _ = await Assert.That(entry.Action).IsEqualTo(AuditAction.Updated);
            _ = await Assert.That(entry.Target).IsEqualTo("docs/a.md");
        }
    }
}
