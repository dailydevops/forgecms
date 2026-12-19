namespace NetEvolve.ForgeCMS.Benchmarks.Support;

using System.Globalization;
using System.Text;

/// <summary>Writes a synthetic content tree (site file, home page, posts) into a folder. Nothing lives in the repository.</summary>
internal static class BenchmarkContent
{
    /// <summary>Creates a new, empty temporary folder name below the temp path.</summary>
    /// <returns>The absolute path (not yet created).</returns>
    internal static string NewTempRoot() =>
        Path.Combine(Path.GetTempPath(), "forgecms-bench-" + Guid.NewGuid().ToString("N"));

    /// <summary>Writes the content tree.</summary>
    /// <param name="root">The content root.</param>
    /// <param name="posts">The number of posts; the tags are <c>bench</c> on every post and <c>tag-0</c> to <c>tag-9</c> in turn.</param>
    /// <param name="bodyBytes">The approximate Markdown body size of each post.</param>
    internal static void Write(string root, int posts, int bodyBytes)
    {
        _ = Directory.CreateDirectory(Path.Combine(root, "pages"));
        _ = Directory.CreateDirectory(Path.Combine(root, "posts"));
        File.WriteAllText(
            Path.Combine(root, "forgecms.yaml"),
            """
            site:
              title: Benchmark site
              baseUrl: https://bench.example.org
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
            """
        );
        File.WriteAllText(
            Path.Combine(root, "pages", "index.md"),
            "---\ntitle: Home\n---\nWelcome to the synthetic site.\n"
        );

        var body = Body(bodyBytes);
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (var i = 1; i <= posts; i++)
        {
            var text =
                $"---\ntitle: Post {i}\ndate: {start.AddHours(i).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}\nsummary: Synthetic post {i}.\ntags: [bench, tag-{i % 10}]\n---\n{body}";
            File.WriteAllText(Path.Combine(root, "posts", $"post-{i:D5}.md"), text);
        }
    }

    /// <summary>Deletes the folder (best effort).</summary>
    /// <param name="root">The folder.</param>
    internal static void Delete(string root)
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the folder may not exist.
        }
    }

    private static string Body(int bytes)
    {
        const string Section =
            "## Section heading\n\nParagraph with *emphasis*, **strong text**, `inline code` and a [link](https://example.org/page).\nLorem ipsum dolor sit amet, consectetur adipiscing elit.\n\n- first item\n- second item\n\n";
        var builder = new StringBuilder();
        while (builder.Length < bytes)
        {
            _ = builder.Append(Section);
        }

        return builder.ToString();
    }
}
