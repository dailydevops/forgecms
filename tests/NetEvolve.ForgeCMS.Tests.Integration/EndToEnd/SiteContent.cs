namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

/// <summary>Writes the synthetic content tree every end-to-end test starts from. Nothing here is real data.</summary>
internal static class SiteContent
{
    /// <summary>A 1x1 transparent PNG.</summary>
    internal static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="
    );

    internal const string Config = """
        site:
          title: E2E Site
          baseUrl: https://e2e.example.org
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            sort: order
            defaultSlot: PageLayout
          - name: posts
            folder: posts
            urlPattern: /posts/{slug}
            sort: date desc
            defaultSlot: PostLayout
            listed: header
            pageSize: 10
        """;

    internal static void WriteDefault(string root)
    {
        _ = Directory.CreateDirectory(root);
        Write(root, "forgecms.yaml", Config);
        Write(root, "pages/index.md", "---\ntitle: Start\norder: 1\n---\nWelcome to the e2e start page.\n");
        Write(root, "pages/about.md", "---\ntitle: About\norder: 2\n---\nAbout single file marker.\n");
        Write(root, "pages/secret.md", "---\ntitle: Secret\ndraft: true\n---\nDraft body marker.\n");
        Write(root, "pages/team/index.md", "---\ntitle: Team\n---\nTeam folder page.\n\n![photo](photo.png)\n");
        WriteBytes(root, "pages/team/photo.png", Png);
        Write(root, "pages/team/notes.xyz", "unknown type payload");
        Write(root, "pages/guide/_index.md", "---\ntitle: Guide\ncascade:\n  showToc: true\n---\nGuide intro.\n");
        Write(root, "pages/guide/first.md", "---\ntitle: First\n---\nFirst guide page.\n");
        Write(root, "pages/auto/one.md", "---\ntitle: One\n---\nOne.\n");
        Write(
            root,
            "posts/2026/2026-12-01-first-post.md",
            "---\ntitle: First post\ndate: 2026-12-01\n---\nPost body marker.\n"
        );
        WriteBytes(root, "media/logo.png", Png);
    }

    internal static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    internal static void WriteBytes(string root, string relative, byte[] bytes)
    {
        var path = Path.Combine(root, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}
