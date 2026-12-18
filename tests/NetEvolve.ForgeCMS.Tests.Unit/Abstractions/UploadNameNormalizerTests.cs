namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions;

using NetEvolve.ForgeCMS.Abstractions.Assets;

public class UploadNameNormalizerTests
{
    [Test]
    [Arguments("Photo.PNG", "photo.png")]
    [Arguments("my photo (1).png", "my-photo--1-.png")]
    [Arguments("x.php.png", "x-php.png")]
    [Arguments("a.b.c.d.pdf", "a-b-c-d.pdf")]
    [Arguments(".hidden.png", "hidden.png")]
    [Arguments("...png", "png")]
    [Arguments("C:\\Users\\me\\evil.png", "evil.png")]
    [Arguments("../../etc/passwd.png", "passwd.png")]
    [Arguments("dir/sub/cat.JPG", "cat.jpg")]
    [Arguments("Ärger über Öl.png", "-rger--ber--l.png")]
    [Arguments("under_score-dash.gif", "under_score-dash.gif")]
    [Arguments("noext", "noext")]
    [Arguments("trailing.", "trailing")]
    [Arguments("con.png", "_con.png")]
    [Arguments("NUL.png", "_nul.png")]
    [Arguments("com1.png", "_com1.png")]
    [Arguments("lpt9.pdf", "_lpt9.pdf")]
    [Arguments("com0.png", "com0.png")]
    [Arguments("console.png", "console.png")]
    [Arguments("", "file")]
    [Arguments("/", "file")]
    [Arguments(".", "file")]
    [Arguments("x.png/", "file")]
    public async Task NormalizeFileName_Maps(string input, string expected) =>
        _ = await Assert.That(UploadNameNormalizer.NormalizeFileName(input)).IsEqualTo(expected);

    [Test]
    public async Task NormalizeFileName_CutsTheStemAtOneHundredCharactersAndKeepsTheExtension()
    {
        var result = UploadNameNormalizer.NormalizeFileName(new string('a', 300) + ".png");

        _ = await Assert.That(result.Length).IsEqualTo(100);
        _ = await Assert.That(result.EndsWith(".png", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task NormalizeFileName_LongExtension_StaysWithinTheLimit()
    {
        var result = UploadNameNormalizer.NormalizeFileName("a." + new string('b', 300));

        _ = await Assert.That(result.Length <= 100).IsTrue();
    }

    [Test]
    public async Task NormalizeFileName_OnlyAllowedCharactersRemain()
    {
        var all = string.Concat(Enumerable.Range(0, 300).Select(i => (char)i)) + ".png";

        var result = UploadNameNormalizer.NormalizeFileName(all);

        _ = await Assert
            .That(result.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-'))
            .IsTrue();
        _ = await Assert.That(result[0]).IsNotEqualTo('.');
    }

    [Test]
    [Arguments(null, "A b.PNG", "media/a-b.png")]
    [Arguments("", "a.png", "media/a.png")]
    [Arguments("Trips/Summer 2024", "Beach.JPG", "media/trips/summer-2024/beach.jpg")]
    [Arguments("media/trips", "a.png", "media/trips/a.png")]
    [Arguments("/trips//2024/", "a.png", "media/trips/2024/a.png")]
    [Arguments("../x", "a.png", "media/x/a.png")]
    public async Task TryBuildPath_AlwaysBelowMedia(string? folder, string name, string expected)
    {
        var ok = UploadNameNormalizer.TryBuildPath(folder, name, out var path);

        _ = await Assert.That(ok).IsTrue();
        _ = await Assert.That(path.Value).IsEqualTo(expected);
    }

    [Test]
    public async Task TryBuildPath_EightFolderLevelsBelowMedia_IsTheLimit()
    {
        _ = await Assert.That(UploadNameNormalizer.TryBuildPath("a/b/c/d/e/f/g/h", "x.png", out var ok)).IsTrue();
        _ = await Assert.That(ok.Value).IsEqualTo("media/a/b/c/d/e/f/g/h/x.png");
        _ = await Assert.That(UploadNameNormalizer.TryBuildPath("a/b/c/d/e/f/g/h/i", "x.png", out _)).IsFalse();
    }

    [Test]
    public async Task TryBuildPath_FolderNameIsNormalizedLikeAFileName()
    {
        _ = await Assert.That(UploadNameNormalizer.TryBuildPath("CON/x.y", "a.png", out var path)).IsTrue();

        _ = await Assert.That(path.Value).IsEqualTo("media/_con/x-y/a.png");
    }
}
