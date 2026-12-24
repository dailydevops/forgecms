namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Diagnostics;

// The generic completeness tests of DiagnosticTextsTests walk every row; this one names the three robots codes and their values.
public class RobotsDiagnosticTextsTests
{
    [Test]
    public async Task TheRobotsCodes_HaveRows_WithTheAgreedValues()
    {
        string[] Of(string code) => [.. DiagnosticTexts.Rows.Where(r => r.Code == code).SelectMany(r => r.Arguments)];

        _ = await Assert.That(Of(ContentDiagnosticCodes.RobotsRuleInvalid)).IsEquivalentTo(["plugin", "reason"]);
        _ = await Assert.That(Of(ContentDiagnosticCodes.RobotsRulesTruncated)).IsEquivalentTo(["limit"]);
        _ = await Assert.That(Of(ContentDiagnosticCodes.RobotsFileHidden)).IsEquivalentTo(["file", "address"]);
        _ = await Assert
            .That(DiagnosticTexts.Reasons)
            .Contains("robotsAgent")
            .And.Contains("robotsPath")
            .And.Contains("robotsKind");
    }
}
