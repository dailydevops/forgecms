namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

/// <summary>The small synthetic content tree of the state coverage (on top of <see cref="SiteContent.WriteDefault"/>). Nothing here is real data.</summary>
internal static class QualityContent
{
    internal static void Seed(string root)
    {
        SiteContent.Write(root, "authors/jane-doe.md", "---\nname: Jane Doe\nbio: A synthetic author.\n---\n");
        SiteContent.Write(
            root,
            "posts/2026/2026-12-02-tagged-post.md",
            "---\ntitle: Tagged post\ndate: 2026-12-02\ntags: [dotnet]\nauthors: [jane-doe]\n---\nA tagged post about welcome words.\n"
        );
        SiteContent.Write(
            root,
            "posts/2026/2026-12-03-code-post.md",
            "---\ntitle: Code post\ndate: 2026-12-03\ntags: [dotnet]\nauthors: [jane-doe]\n---\nA post with code.\n\n```csharp\nConsole.WriteLine(\"hello\");\n```\n"
        );
        SiteContent.Write(
            root,
            "pages/gallery/index.md",
            "---\ntitle: Gallery\n---\nPreview text marker.\n\n![Site logo](/media/logo.png)\n\n![Local photo](photo.png)\n"
        );
        SiteContent.WriteBytes(root, "pages/gallery/photo.png", SiteContent.Png);
    }
}
