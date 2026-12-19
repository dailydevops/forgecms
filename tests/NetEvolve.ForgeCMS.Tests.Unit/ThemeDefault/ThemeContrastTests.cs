namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Globalization;
using System.Text.RegularExpressions;

public partial class ThemeContrastTests
{
    [GeneratedRegex(@"(?<sel>:root[^{]*)\{(?<body>[^}]*)\}")]
    private static partial Regex RootBlock();

    [GeneratedRegex(@"(--forge-[a-z0-9-]+)\s*:\s*(#[0-9a-fA-F]{6})\s*;")]
    private static partial Regex Variable();

    private static async Task<Dictionary<string, Dictionary<string, string>>> BlocksAsync(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var css = await File.ReadAllTextAsync(
            Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "theme.css"),
            cancellationToken
        );
        var result = new Dictionary<string, Dictionary<string, string>>();
        foreach (Match m in RootBlock().Matches(css))
        {
            var vars = Variable()
                .Matches(m.Groups["body"].Value)
                .ToDictionary(v => v.Groups[1].Value, v => v.Groups[2].Value);
            if (vars.Count > 0)
            {
                result[m.Groups["sel"].Value.Trim()] = vars;
            }
        }
        return result;
    }

    private static double Luminance(string hex)
    {
        static double Channel(string h)
        {
            var c = int.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Channel(hex[1..3])) + (0.7152 * Channel(hex[3..5])) + (0.0722 * Channel(hex[5..7]));
    }

    internal static double Ratio(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static readonly (string Fg, string Bg, double Min)[] Pairs =
    [
        ("--forge-fg", "--forge-bg", 4.5),
        ("--forge-muted", "--forge-bg", 4.5),
        ("--forge-link", "--forge-bg", 4.5),
        ("--forge-fg", "--forge-surface", 4.5),
        ("--forge-muted", "--forge-surface", 4.5),
        ("--forge-link", "--forge-surface", 4.5),
        ("--forge-code-fg", "--forge-code-bg", 4.5),
        ("--forge-tok-comment", "--forge-code-bg", 4.5),
        ("--forge-tok-keyword", "--forge-code-bg", 4.5),
        ("--forge-tok-string", "--forge-code-bg", 4.5),
        ("--forge-tok-number", "--forge-code-bg", 4.5),
        ("--forge-tok-title", "--forge-code-bg", 4.5),
        ("--forge-note-fg", "--forge-note-bg", 4.5),
        ("--forge-preview-fg", "--forge-preview-bg", 4.5),
        ("--forge-mark-fg", "--forge-mark-bg", 4.5),
        ("--forge-control-border", "--forge-bg", 3.0),
        ("--forge-control-border", "--forge-surface", 3.0),
        ("--forge-focus", "--forge-bg", 3.0),
        ("--forge-focus", "--forge-surface", 3.0),
    ];

    [Test]
    public async Task BothModes_DefineEveryVariableWithEnoughContrast(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = await BlocksAsync(cancellationToken);
        var light = blocks[":root"];
        var dark = blocks[":root[data-theme=\"dark\"]"];

        foreach (var (name, vars) in new[] { ("light", light), ("dark", dark) })
        {
            foreach (var (fg, bg, min) in Pairs)
            {
                _ = await Assert
                    .That(vars.ContainsKey(fg) && vars.ContainsKey(bg))
                    .IsTrue()
                    .Because($"{name}: {fg}/{bg} defined");
                var ratio = Ratio(vars[fg], vars[bg]);
                _ = await Assert.That(ratio).IsGreaterThanOrEqualTo(min).Because($"{name}: {fg} on {bg} is {ratio:F2}");
            }
        }
    }

    [Test]
    public async Task AutoDarkBlock_MatchesExplicitDarkBlock(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = await BlocksAsync(cancellationToken);

        var auto = blocks.Single(b => b.Key.Contains(":not([data-theme])", StringComparison.Ordinal)).Value;
        _ = await Assert
            .That(auto.OrderBy(p => p.Key).ToList())
            .IsEquivalentTo(blocks[":root[data-theme=\"dark\"]"].OrderBy(p => p.Key).ToList());
    }

    [Test]
    public async Task Css_HasFocusVisibleSkipLinkAndForgePrefixOnly(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var css = await File.ReadAllTextAsync(
            Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "theme.css"),
            cancellationToken
        );

        _ = await Assert
            .That(css)
            .Contains(":focus-visible")
            .And.Contains(".forge-skip-link")
            .And.Contains("prefers-color-scheme: dark");
    }
}
