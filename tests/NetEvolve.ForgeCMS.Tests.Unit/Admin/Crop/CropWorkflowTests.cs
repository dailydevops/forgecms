namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Crop;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Admin.Crop;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class CropWorkflowTests
{
    private static readonly CropRect Valid = new(0, 0, 300, 150);

    [Test]
    [Arguments(RoleHost.AuthorClaim, false)]
    [Arguments(RoleHost.EditorClaim, true)]
    [Arguments(RoleHost.AdminClaim, true)]
    public async Task Role_Matrix_LoadAndSave(string role, bool allowed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(role);
        _ = await host.SeedAsync();
        using var scope = host.Roles.Context.Services.CreateScope();
        var workflow = host.Workflow(scope);

        var load = await workflow.LoadAsync("media/a.png", cancellationToken);
        var error = await workflow.SaveAsync("media/a.png", "hero", Valid, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(load.IsSuccess).IsEqualTo(allowed);
            _ = await Assert.That(error).IsEqualTo(allowed ? null : "NotPermitted");
            _ = await Assert.That(host.Crops.Saved.Count).IsEqualTo(allowed ? 1 : 0);
        }
    }

    [Test]
    public async Task Load_ReportsTheSizeAndTheSavedCrops(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(width: 640, height: 480);
        _ = await host.SeedAsync();
        host.Crops.Existing["card"] = new CropRect(1, 2, 3, 3);
        using var scope = host.Roles.Context.Services.CreateScope();

        var load = await host.Workflow(scope).LoadAsync("media/a.png", cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(load.IsSuccess).IsTrue();
            _ = await Assert.That((load.Width, load.Height)).IsEqualTo((640, 480));
            _ = await Assert.That(load.Crops["card"]).IsEqualTo(new CropRect(1, 2, 3, 3));
        }
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("../x.png")]
    [Arguments("content/a.png")]
    [Arguments("media/missing.png")]
    [Arguments("media/_variants/a.png/hero-320.webp")]
    [Arguments("media/readme.pdf")]
    public async Task Load_OfAnythingButAnExistingImageBelowMedia_IsNotFound(
        string? path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        _ = await host.SeedAsync("media/readme.pdf", "application/pdf");
        _ = await host.SeedAsync("media/_variants/a.png/hero-320.webp", "image/webp");
        _ = await host.SeedAsync("content/a.png");
        using var scope = host.Roles.Context.Services.CreateScope();

        var load = await host.Workflow(scope).LoadAsync(path, cancellationToken);

        _ = await Assert.That(load.ErrorKey).IsEqualTo("CropNotFound");
    }

    [Test]
    public async Task Load_WithoutAProcessor_IsUnavailable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(withProcessor: false);
        _ = await host.SeedAsync();
        using var scope = host.Roles.Context.Services.CreateScope();

        var load = await host.Workflow(scope).LoadAsync("media/a.png", cancellationToken);

        _ = await Assert.That(load.ErrorKey).IsEqualTo("CropUnavailable");
    }

    [Test]
    public async Task Load_OfAnUnreadableImage_IsReportedWithoutDetails(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        host.Processor.Failure = ImageProcessingFailure.CorruptInput;
        using var scope = host.Roles.Context.Services.CreateScope();

        var load = await host.Workflow(scope).LoadAsync("media/a.png", cancellationToken);

        _ = await Assert.That(load.ErrorKey).IsEqualTo("CropImageUnreadable");
    }

    [Test]
    public async Task Load_WhenTheCropServiceFails_IsNotFound(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        host.Crops.Failure = new InvalidOperationException("secret detail");
        host.Crops.FailOnRead = true;
        using var scope = host.Roles.Context.Services.CreateScope();

        var load = await host.Workflow(scope).LoadAsync("media/a.png", cancellationToken);

        _ = await Assert.That(load.ErrorKey).IsEqualTo("CropNotFound");
    }

    [Test]
    public async Task Save_StoresTheCropOfThePlacement(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        using var scope = host.Roles.Context.Services.CreateScope();

        var error = await host.Workflow(scope).SaveAsync("media/a.png", "hero", Valid, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsNull();
            _ = await Assert.That(host.Crops.Saved.Single().Placement).IsEqualTo("hero");
            _ = await Assert.That(host.Crops.Saved.Single().Path.Value).IsEqualTo("media/a.png");
            _ = await Assert.That(host.Crops.Saved.Single().Crop).IsEqualTo(Valid);
        }
    }

    [Test]
    [Arguments(0, 0, 500, 250, "CropOutOfBounds")]
    [Arguments(0, 0, 8, 4, "CropTooSmall")]
    [Arguments(0, 0, 300, 300, "CropRatio")]
    public async Task Save_ValidatesAgainstTheImageAndThePlacement(
        int x,
        int y,
        int width,
        int height,
        string expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        using var scope = host.Roles.Context.Services.CreateScope();

        var error = await host.Workflow(scope)
            .SaveAsync("media/a.png", "hero", new CropRect(x, y, width, height), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsEqualTo(expected);
            _ = await Assert.That(host.Crops.Saved).IsEmpty();
        }
    }

    [Test]
    public async Task Save_ForAnUnknownPlacementOrAnotherImage_IsRefused(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        using var scope = host.Roles.Context.Services.CreateScope();
        var workflow = host.Workflow(scope);

        using (Assert.Multiple())
        {
            _ = await Assert
                .That(await workflow.SaveAsync("media/a.png", "nope", Valid, cancellationToken))
                .IsEqualTo("CropUnknownPlacement");
            _ = await Assert
                .That(await workflow.SaveAsync("media/missing.png", "hero", Valid, cancellationToken))
                .IsEqualTo("CropNotFound");
            _ = await Assert.That(host.Crops.Saved).IsEmpty();
        }
    }

    [Test]
    public async Task Save_WhenTheServiceFails_ReportsAKeyOnly(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        host.Crops.Failure = new InvalidOperationException("secret detail");
        using var scope = host.Roles.Context.Services.CreateScope();

        var error = await host.Workflow(scope).SaveAsync("media/a.png", "hero", Valid, cancellationToken);

        _ = await Assert.That(error).IsEqualTo("CropSaveFailed");
    }

    [Test]
    public async Task Save_WithNoCrop_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        using var scope = host.Roles.Context.Services.CreateScope();
        var workflow = host.Workflow(scope);

        _ = await Assert
            .That(async () => await workflow.SaveAsync("media/a.png", "hero", null!, cancellationToken))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Save_WritesOneAuditEntryForTheActor(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var asset = await host.SeedAsync();
        using var scope = host.Roles.Context.Services.CreateScope();

        _ = await host.Workflow(scope).SaveAsync("media/a.png", "hero", Valid, cancellationToken);

        var entry = host.Audit.Entries.Single();
        using (Assert.Multiple())
        {
            _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
            _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.Admin);
            _ = await Assert.That(entry.Action).IsEqualTo(AuditAction.Updated);
            _ = await Assert.That(entry.TargetType).IsEqualTo(AuditTargetType.Asset);
            _ = await Assert.That(entry.Target).IsEqualTo("media/a.png (crop hero)");
            _ = await Assert.That(entry.TargetId).IsEqualTo(asset.Id.ToString());
            _ = await Assert.That(entry.Version).IsNull();
        }
    }

    [Test]
    public async Task Save_OfAPathTooLongForTheSuffix_AuditsThePlainPath(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var path = "media/" + new string('a', AuditEntry.MaxTargetLength - 10) + ".png";
        _ = await host.SeedAsync(path);
        using var scope = host.Roles.Context.Services.CreateScope();

        _ = await host.Workflow(scope).SaveAsync(path, "hero", Valid, cancellationToken);

        _ = await Assert.That(host.Audit.Entries.Single().Target).IsEqualTo(path);
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim, "media/a.png", "hero", 300, false)]
    [Arguments(RoleHost.EditorClaim, "media/a.png", "nope", 300, false)]
    [Arguments(RoleHost.EditorClaim, "media/a.png", "hero", 500, false)]
    [Arguments(RoleHost.EditorClaim, "media/missing.png", "hero", 300, false)]
    [Arguments(RoleHost.EditorClaim, "media/a.png", "hero", 300, true)]
    public async Task Save_ThatStoresNothing_WritesNoAuditEntry(
        string role,
        string path,
        string placement,
        int width,
        bool serviceFails,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(role);
        _ = await host.SeedAsync();
        host.Crops.Failure = serviceFails ? new InvalidOperationException("synthetic") : null;
        using var scope = host.Roles.Context.Services.CreateScope();

        var error = await host.Workflow(scope)
            .SaveAsync(path, placement, new CropRect(0, 0, width, width / 2), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsNotNull();
            _ = await Assert.That(host.Audit.Entries).IsEmpty();
        }
    }

    [Test]
    public async Task Save_WhenTheAuditStoreFails_StillSucceeds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        host.Audit.Failure = new IOException("synthetic");
        using var scope = host.Roles.Context.Services.CreateScope();

        var error = await host.Workflow(scope).SaveAsync("media/a.png", "hero", Valid, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsNull();
            _ = await Assert.That(host.Crops.Saved).Count().IsEqualTo(1);
        }
    }

    [Test]
    public async Task Save_CancelledAfterTheCropIsStored_IsStillAudited(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        host.Crops.AfterSave = source.Cancel;
        using var scope = host.Roles.Context.Services.CreateScope();

        _ = await host.Workflow(scope).SaveAsync("media/a.png", "hero", Valid, source.Token);

        _ = await Assert.That(host.Audit.Entries).Count().IsEqualTo(1);
    }
}
