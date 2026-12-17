namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using NetEvolve.ForgeCMS.FlatFile.Watching;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class ContentStabilityTests
{
    [Test]
    public async Task Changed_NamesFilesThatChangedAppearedOrVanished(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/same.md", "x");
        fixture.Write("docs/edit.md", "x");
        fixture.Write("docs/gone.md", "x");
        var before = ContentStability.Capture(fixture.Root, []);

        fixture.Write("docs/edit.md", "longer");
        File.Delete(Path.Combine(fixture.Root, "docs/gone.md"));
        fixture.Write("docs/new.md", "x");
        var changed = ContentStability.Changed(before, ContentStability.Capture(fixture.Root, []));

        _ = await Assert.That(changed).IsEquivalentTo(["docs/edit.md", "docs/gone.md", "docs/new.md"]);
    }

    [Test]
    public async Task Capture_ReportsLockedFilesAsUnreadable_AndSkipsHiddenOnes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "x");
        fixture.Write("docs/.hidden.md", "x");
        var unreadable = new List<string>();

        Dictionary<string, (long Length, long Ticks)> stamps;
        await using (
            var stream = new FileStream(
                Path.Combine(fixture.Root, "docs/a.md"),
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None
            )
        )
        {
            stamps = ContentStability.Capture(fixture.Root, unreadable);
            _ = await Assert.That(stream.CanRead).IsTrue();
        }

        _ = await Assert.That(unreadable).IsEquivalentTo(["docs/a.md"]);
        _ = await Assert.That(stamps.Count).IsEqualTo(0);
    }
}
