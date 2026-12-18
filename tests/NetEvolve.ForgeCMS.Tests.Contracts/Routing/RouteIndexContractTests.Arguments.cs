namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;

/// <summary>
/// The named values of the pre-save check (WP-131b): every index fills the arguments of the draft check, so that the
/// admin can build a localized text without English fragments.
/// </summary>
public abstract partial class RouteIndexContractTests
{
    [Test]
    [Arguments("no-slash", "noLeadingSlash")]
    [Arguments("/a/../b", "dotSegment")]
    [Arguments("/a%41b", "percentEscape")]
    [Arguments("/a b", "forbiddenCharacter")]
    public async Task ValidatePermalink_Invalid_CarriesKindDraftAndAKnownReason(string value, string reason)
    {
        var index = await Make([Pages], [F("pages/x.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Arguments.Values["kind"]).IsEqualTo("draft");
        _ = await Assert.That(result.Arguments.Values["reason"]).IsEqualTo(reason);
        _ = await Assert.That(DiagnosticsDocTable.Reasons().Contains(result.Arguments.Values["reason"])).IsTrue();
    }

    [Test]
    public async Task ValidatePermalink_Collision_CarriesKindDraftAndTheAddress()
    {
        var index = await Make([Pages], [F("pages/x.md"), F("pages/other.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/other/", default);

        _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
        _ = await Assert.That(result.Arguments.Values["kind"]).IsEqualTo("draft");
        _ = await Assert.That(result.Arguments.Values["address"]).IsEqualTo("/other");
    }

    [Test]
    public async Task ValidatePermalink_Valid_HasNoArguments()
    {
        var index = await Make([Pages], [F("pages/x.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/fresh", default);

        _ = await Assert.That(result.Arguments.Values).IsEmpty();
    }

    [Test]
    public async Task Collisions_Derived_CarriesKindDraftAndTheAddress()
    {
        var index = await Make([Pages], [F("pages/x.md"), F("pages/y.md", ("permalink", "/x"))]);

        var found = await index.GetProspectiveCollisionsAsync(new ContentPath("pages/x.md"), "/moved", default);

        var collision = found.Single(c => c.Code == "DuplicateRoute");
        _ = await Assert.That(collision.Arguments.Values["kind"]).IsEqualTo("draft");
        _ = await Assert.That(collision.Arguments.Values["address"]).IsEqualTo(collision.Address);
    }

    [Test]
    public async Task Collisions_MovedFile_CarriesKindDraftFileWithFileAndAddress()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/b.md", ("permalink", "/moved/pic.png"))]
        );

        var found = await index.GetProspectiveCollisionsAsync(new ContentPath("pages/a/index.md"), "/moved", default);

        var collision = found.Single();
        _ = await Assert.That(collision.Arguments.Values["kind"]).IsEqualTo("draftFile");
        _ = await Assert.That(collision.Arguments.Values["file"]).IsEqualTo("pic.png");
        _ = await Assert.That(collision.Arguments.Values["address"]).IsEqualTo("/moved/pic.png");
    }

    [Test]
    public async Task Unmoved_CarriesAKnownReasonCode()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/a%41b.png")]);

        var found = await index.GetProspectiveUnmovedFilesAsync(new ContentPath("pages/a/index.md"), "/moved", default);

        _ = await Assert.That(found.Single().ReasonCode).IsEqualTo("percentEscape");
        _ = await Assert.That(DiagnosticsDocTable.Reasons().Contains(found.Single().ReasonCode!)).IsTrue();
    }
}
